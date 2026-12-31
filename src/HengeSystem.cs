using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>Sent after the seals for Henge: what to become.</summary>
    [ProtoContract]
    public class HengePacket
    {
        /// <summary>"creature" or "block".</summary>
        [ProtoMember(1)] public string Kind;
        [ProtoMember(2)] public long EntityId;
        [ProtoMember(3)] public int X;
        [ProtoMember(4)] public int Y;
        [ProtoMember(5)] public int Z;
    }

    /// <summary>
    /// Henge no Jutsu (Transformation). After the seals, a prompt asks whether to
    /// become the creature or the object you're looking at. Your own body is hidden
    /// and a copy of that creature or object moves with you. Wild creatures don't
    /// target you while you're disguised. It drains chakra, and ends when you're
    /// hurt, run out of chakra, or press Shift+7 again.
    /// </summary>
    public class HengeSystem : ModSystem
    {
        public const string DisguisedAttr = "shinobiarts:disguised";
        const string HarmonyId = "shinobiarts.henge";

        ICoreServerAPI sapi;
        ICoreClientAPI capi;
        Harmony harmony;
        ShinobiConfig Config => (sapi ?? (ICoreAPI)capi).ModLoader.GetModSystem<ChakraSystem>().Config;

        readonly Dictionary<long, EntityDisguise> disguises = new();
        readonly System.Runtime.CompilerServices.ConditionalWeakTable<EntityPlayer, object> hooked = new(); // by entity object: a relogged player is a new entity with the same id

        static void PatchRepulse(Harmony h)
        {
            var t = AccessTools.TypeByName("Vintagestory.GameContent.EntityBehaviorRepulseAgents");
            var m = t == null ? null : AccessTools.DeclaredMethod(t, "OnGameTick");
            if (m != null) h.Patch(m, prefix: new HarmonyMethod(typeof(HengeSystem), nameof(SkipRepulseIfDisguised)));
        }

        public static bool IsDisguised(Entity e) => e?.WatchedAttributes.GetBool(DisguisedAttr) ?? false;

        public override void Start(ICoreAPI api)
        {
            api.RegisterEntity(EntityDisguise.ClassName, typeof(EntityDisguise));

            // Shared patch: wild creatures don't pick disguised players as targets.
            harmony = new Harmony(HarmonyId + "." + api.Side);
            var postfix = new HarmonyMethod(typeof(HengeSystem), nameof(TargetablePostfix));
            foreach (var name in new[] { "Vintagestory.GameContent.AiTaskBaseTargetable", "Vintagestory.GameContent.AiTaskBaseTargetableR" })
            {
                var t = AccessTools.TypeByName(name);
                var m = t == null ? null : AccessTools.DeclaredMethod(t, "IsTargetableEntity");
                if (m != null && api.Side == EnumAppSide.Server) harmony.Patch(m, postfix: postfix);
            }
        }

        // __0 = the first argument (the would-be target); its name differs between the two AI base classes.
        static void TargetablePostfix(Entity __0, ref bool __result)
        {
            if (__result && __0 is EntityPlayer && IsDisguised(__0)) __result = false;
        }

        // ---------------- Server ----------------

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            api.Network.GetChannel(ChakraSystem.ChannelName).SetMessageHandler<HengePacket>(OnHenge);
            api.Event.RegisterGameTickListener(OnServerTick, 500);
            api.Event.PlayerNowPlaying += p => { Hook(p.Entity); End(p.Entity); };
            api.Event.PlayerRespawn += p => Hook(p.Entity);
            api.Event.PlayerDeath += (p, ds) => End(p.Entity);
            api.Event.PlayerDisconnect += p => End(p.Entity);
        }

        void Hook(EntityPlayer e)
        {
            if (e == null || hooked.TryGetValue(e, out _)) return;
            var health = e.GetBehavior<EntityBehaviorHealth>();
            if (health == null) return;
            health.onDamaged += (dmg, src) =>
            {
                if (dmg > 0 && IsDisguised(e) && src?.Type != EnumDamageType.Heal) End(e, poof: true);
                return dmg;
            };
            hooked.Add(e, HookedMark);
        }
        static readonly object HookedMark = new();

        /// <summary>Server: Shift+7 while disguised ends it.</summary>
        public void ToggleOff(IServerPlayer player) => End(player.Entity, poof: true);

        public const string CreatureAttr = "shinobiarts:hengeCreature";
        public const string CreatureTexAttr = "shinobiarts:hengeTexIndex";

        public static string GetCreatureCode(Entity e) => e?.WatchedAttributes.GetString(CreatureAttr);

        void OnHenge(IServerPlayer player, HengePacket p)
        {
            var e = player.Entity;
            if (e == null || !e.Alive || p == null) return;
            End(e);

            string creatureCode = null;
            int texIndex = 0;
            EntityDisguise d = null;
            if (p.Kind == "creature")
            {
                // A real but AI-less copy of the creature (so path-tracing renderers like VSPT,
                // which only draw real world entities, can see it). Each client glues it onto
                // the player every frame and animates it (HengeForms).
                var target = sapi.World.GetEntityById(p.EntityId);
                if (target == null || target is EntityPlayer || target.Pos.DistanceTo(e.Pos) > 24) return;
                creatureCode = target.Code.ToShortString();
                texIndex = target.WatchedAttributes.GetInt("textureIndex");
                var props = target.Properties.Clone();
                props.Class = EntityDisguise.ClassName;
                props.Server.BehaviorsAsJsonObj = Array.Empty<JsonObject>(); // a puppet: no AI, no health
                d = (EntityDisguise)sapi.World.ClassRegistry.CreateEntity(props);
                if (target.WatchedAttributes.HasAttribute("textureIndex")) d.WatchedAttributes["textureIndex"] = target.WatchedAttributes["textureIndex"].Clone();
            }
            else
            {
                var bpos = new BlockPos(p.X, p.Y, p.Z, e.Pos.Dimension);
                var block = sapi.World.BlockAccessor.GetBlock(bpos);
                if (block == null || block.Id == 0 || bpos.DistanceTo(e.Pos.AsBlockPos) > 24) return;
                var type = sapi.World.GetEntityType(new AssetLocation("shinobiarts", "blockdisguise"));
                if (type == null) return;
                d = (EntityDisguise)sapi.World.ClassRegistry.CreateEntity(type);
                d.WatchedAttributes.SetString(BlockDisguiseRenderer.BlockCodeAttr, block.Code.ToShortString());
            }

            if (!sapi.ModLoader.GetModSystem<ChakraSystem>().TrySpendExact(e, Config.HengeChakraCost, Config.BoltChakraGrowth))
            {
                player.SendIngameError("shinobiarts-nochakra", "Not enough chakra.");
                return;
            }

            if (d != null)
            {
                d.Caster = e;
                d.IsBlock = creatureCode == null;
                d.WatchedAttributes.SetLong("casterId", e.EntityId);
                d.Follow();
                sapi.World.SpawnEntity(d);
                disguises[e.EntityId] = d;
            }

            if (creatureCode != null)
            {
                e.WatchedAttributes.SetString(CreatureAttr, creatureCode);
                e.WatchedAttributes.SetInt(CreatureTexAttr, texIndex);
            }
            e.WatchedAttributes.SetBool(DisguisedAttr, true);
            Smoke(e.Pos.XYZ);

            sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(e, AbilitySystem.Henge, Config.ProficiencyPerBoltCast);
            sapi.ModLoader.GetModSystem<SkillSystem>().AddSkillUse(e, SkillSystem.Ninjutsu, Config.BoltCastXp);
        }

        void OnServerTick(float dt)
        {
            foreach (IPlayer p in sapi.World.AllOnlinePlayers)
            {
                var e = p.Entity;
                if (e == null || !IsDisguised(e)) continue;
                if (!e.Alive) { End(e); continue; }

                // An object disguise whose block entity vanished ends the jutsu.
                if (disguises.TryGetValue(e.EntityId, out var d) && (d == null || !d.Alive)) { End(e); continue; }

                float drain = Config.HengeChakraPerSecond * dt * ProficiencySystem.CostMul(e, AbilitySystem.Henge)
                    * PerkSystem.BranchCostMul(e, SkillSystem.Ninjutsu);
                bool paid;
                using (ChakraSenseSystem.Scope(AbilitySystem.Henge)) paid = sapi.ModLoader.GetModSystem<ChakraSystem>().TrySpendExact(e, drain, 0);
                if (!paid)
                {
                    (p as IServerPlayer)?.SendIngameError("shinobiarts-nochakra", "Out of chakra. Your transformation fades.");
                    End(e, poof: true);
                    continue;
                }
                sapi.ModLoader.GetModSystem<ProficiencySystem>().Add(e, AbilitySystem.Henge, Config.ProficiencyPerActiveSecond * dt);
            }
        }

        void End(EntityPlayer e, bool poof = false)
        {
            if (e == null) return;
            bool was = IsDisguised(e);
            if (disguises.TryGetValue(e.EntityId, out var d))
            {
                disguises.Remove(e.EntityId);
                if (d != null && d.Alive) d.Die(EnumDespawnReason.Removed);
            }
            if (was)
            {
                e.WatchedAttributes.SetBool(DisguisedAttr, false);
                e.WatchedAttributes.RemoveAttribute(CreatureAttr);
                if (poof) Smoke(e.Pos.XYZ);
            }
        }
        void Smoke(Vec3d at)
        {
            sapi.World.SpawnParticles(new SimpleParticleProperties(40, 60, ColorUtil.ToRgba(200, 230, 230, 230),
                at.AddCopy(-0.5, 0, -0.5), at.AddCopy(0.5, 1.8, 0.5), new Vec3f(-0.8f, 0f, -0.8f), new Vec3f(0.8f, 0.8f, 0.8f),
                1.2f, -0.03f, 0.6f, 1.4f, EnumParticleModel.Quad)
            {
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 1.2f),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, -120f)
            });
            sapi.World.PlaySoundAt(new AssetLocation("game", "sounds/effect/swoosh"), at.X, at.Y, at.Z, null, true, 12, 0.6f);
        }

        // ---------------- Client ----------------

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.RegisterEntityRendererClass("ShinobiBlockDisguise", typeof(BlockDisguiseRenderer));
            PatchRepulse(harmony);

            // Hide a disguised player's own body, nametag and held items. These hooks sit on
            // every creature's drawing code, so they are only put in place while someone is
            // actually disguised (always-on hooks there caused heavy stutter with renderer mods).
            renderHarmony = new Harmony(HarmonyId + ".render");
            api.Event.RegisterGameTickListener(_ => UpdateRenderPatches(), 250);
        }

        Harmony renderHarmony;
        bool renderPatched;

        void UpdateRenderPatches()
        {
            bool needed = false;
            foreach (var p in capi.World.AllOnlinePlayers)
            {
                if (IsDisguised(p.Entity)) { needed = true; break; }
            }
            if (needed == renderPatched) return;

            try
            {
                if (needed)
                {
                    var prefix = new HarmonyMethod(typeof(HengeSystem), nameof(SkipIfDisguised));
                    foreach (var typeName in new[] { "Vintagestory.GameContent.EntityShapeRenderer", "Vintagestory.GameContent.EntityPlayerShapeRenderer" })
                    {
                        var t = AccessTools.TypeByName(typeName);
                        if (t == null) continue;
                        foreach (var mName in new[] { "DoRender3DOpaque", "DoRender3DOpaqueBatched", "DoRender2D", "DoRender3DOIT", "DoRender3DAfterOIT" })
                        {
                            var m = AccessTools.DeclaredMethod(t, mName);
                            if (m != null) renderHarmony.Patch(m, prefix: prefix);
                        }
                    }
                }
                else renderHarmony.UnpatchAll(renderHarmony.Id);
                renderPatched = needed;
            }
            catch (Exception ex)
            {
                capi.Logger.Error("[shinobiarts] Could not {0} disguise render hooks: {1}", needed ? "add" : "remove", ex.Message);
                renderPatched = needed; // don't retry every tick
            }
        }

        /// <summary>
        /// A disguised player stands inside their disguise; the game's "don't overlap" push
        /// between creatures kept shoving them forward. Disguised players don't get pushed.
        /// </summary>
        static bool SkipRepulseIfDisguised(EntityBehavior __instance)
            => __instance.entity is not EntityPlayer || !IsDisguised(__instance.entity);

        static bool SkipIfDisguised(EntityRenderer __instance)
            => (__instance.entity is not EntityPlayer || !IsDisguised(__instance.entity))
               && !HengeForms.HideOwnFormNow(__instance.entity);

        /// <summary>Client: after the seals, ask what to become.</summary>
        public void ClientChoose()
        {
            var plr = capi.World.Player;
            var ent = plr.CurrentEntitySelection?.Entity;
            var blockSel = plr.CurrentBlockSelection;
            if (ent is EntityPlayer) ent = null;
            Block block = blockSel == null ? null : capi.World.BlockAccessor.GetBlock(blockSel.Position);

            if (ent == null && (block == null || block.Id == 0))
            {
                capi.TriggerIngameError(this, "shinobiarts-henge", "Look at a creature or an object to copy, then use Henge.");
                return;
            }

            var dlg = new GuiDialogHengeChoice(capi,
                ent == null ? null : ent.GetName(),
                block == null || block.Id == 0 ? null : block.GetPlacedBlockName(capi.World, blockSel.Position),
                kind =>
                {
                    var pkt = new HengePacket { Kind = kind };
                    if (kind == "creature") pkt.EntityId = ent.EntityId;
                    else { pkt.X = blockSel.Position.X; pkt.Y = blockSel.Position.Y; pkt.Z = blockSel.Position.Z; }
                    capi.Network.GetChannel(ChakraSystem.ChannelName).SendPacket(pkt);
                });
            dlg.TryOpen();
        }

        public override void Dispose()
        {
            harmony?.UnpatchAll(harmony.Id);
            renderHarmony?.UnpatchAll(renderHarmony.Id);
        }
    }

    /// <summary>The creature or object a disguised player appears as. Follows the player.</summary>
    public class EntityDisguise : EntityAgent
    {
        public const string ClassName = "ShinobiDisguise";
        public Entity Caster;
        public bool IsBlock;

        public override bool StoreWithChunk => false;
        public override bool ApplyGravity => false;

        public void Follow()
        {
            if (Caster == null) return;
            Pos.SetPos(Caster.Pos.X, Caster.Pos.Y, Caster.Pos.Z);
            Pos.Yaw = IsBlock ? 0 : Caster.Pos.Yaw;
            Pos.HeadYaw = IsBlock ? 0 : Caster.Pos.HeadYaw;
        }

        public override void OnGameTick(float dt)
        {
            if (World.Side != EnumAppSide.Server) { base.OnGameTick(dt); return; }
            if (Caster == null || !Caster.Alive) { Die(EnumDespawnReason.Removed); return; }

            Follow();
            // Animation is done on each player's screen (HengeForms), where the creature is
            // glued to the player every frame.
        }

        /// <summary>Hitting the disguise hits the ninja inside (and breaks the disguise).</summary>
        public override bool ReceiveDamage(DamageSource damageSource, float damage)
        {
            if (World.Side == EnumAppSide.Server && Caster != null) return Caster.ReceiveDamage(damageSource, damage);
            return false;
        }
    }

    /// <summary>Draws a block at the disguise entity's position.</summary>
    public class BlockDisguiseRenderer : EntityRenderer
    {
        /// <summary>The block a disguise looks like, set on the disguise by the server.</summary>
        internal const string BlockCodeAttr = "blockCode";

        MultiTextureMeshRef meshRef;
        readonly Matrixf modelMat = new Matrixf();

        public BlockDisguiseRenderer(Entity entity, ICoreClientAPI api) : base(entity, api) { }

        /// <summary>Builds the block model once the block code has arrived from the server.</summary>
        bool EnsureMesh()
        {
            if (meshRef != null) return true;
            string code = entity.WatchedAttributes.GetString(BlockCodeAttr);
            if (code == null) return false; // not synced yet; try again next frame
            var block = capi.World.GetBlock(new AssetLocation(code));
            if (block == null || block.Id == 0) { failed = true; capi.Logger.Warning("[shinobiarts] Disguise block {0} not found", code); return false; }
            capi.Tesselator.TesselateBlock(block, out MeshData mesh);
            if (mesh == null || mesh.VerticesCount == 0) { failed = true; capi.Logger.Warning("[shinobiarts] Disguise block {0} has no model to copy", code); return false; }
            meshRef = capi.Render.UploadMultiTextureMesh(mesh);
            return true;
        }

        public override void DoRender3DOpaque(float dt, bool isShadowPass)
        {
            // The shadow pass runs with the game's shadow shader bound; using our own
            // shader there crashed the game. The object just casts no shadow.
            if (isShadowPass || failed || !EnsureMesh()) return;
            var rpi = capi.Render;
            var cam = capi.World.Player.Entity.CameraPos;
            var pos = entity.Pos;

            // If another shader is active, pause it and restore it afterwards.
            var previous = rpi.CurrentActiveShader;
            try
            {
                previous?.Stop();
                rpi.GlToggleBlend(false);
                var prog = rpi.PreparedStandardShader((int)pos.X, (int)pos.Y, (int)pos.Z);
                prog.ModelMatrix = modelMat.Identity().Translate(pos.X - 0.5 - cam.X, pos.Y - cam.Y, pos.Z - 0.5 - cam.Z).Values;
                prog.ViewMatrix = rpi.CameraMatrixOriginf;
                prog.ProjectionMatrix = rpi.CurrentProjectionMatrix;
                rpi.RenderMultiTextureMesh(meshRef, "tex");
                prog.Stop();
            }
            catch (Exception ex)
            {
                // Never take the game down over a disguise: stop drawing it instead.
                failed = true;
                capi.Logger.Error("[shinobiarts] Object disguise can't be drawn, hiding it: {0}", ex);
            }
            finally
            {
                previous?.Use();
            }
        }

        bool failed;

        public override void Dispose()
        {
            meshRef?.Dispose();
            meshRef = null;
        }
    }

    /// <summary>Henge prompt: become the creature or the object you're looking at.</summary>
    public class GuiDialogHengeChoice : GuiDialog
    {
        readonly string creatureName, blockName;
        readonly Action<string> onPick;

        public GuiDialogHengeChoice(ICoreClientAPI capi, string creatureName, string blockName, Action<string> onPick) : base(capi)
        {
            this.creatureName = creatureName;
            this.blockName = blockName;
            this.onPick = onPick;
        }

        public override string ToggleKeyCombinationCode => null;

        public override void OnGuiOpened()
        {
            const double w = 320;
            var bg = ElementBounds.Fill.WithFixedPadding(GuiStyle.ElementToDialogPadding);
            bg.BothSizing = ElementSizing.FitToChildren;

            var compo = capi.Gui.CreateCompo("shinobiarts-henge", ElementStdBounds.AutosizedMainDialog.WithAlignment(EnumDialogArea.CenterMiddle))
                .AddShadedDialogBG(bg)
                .AddDialogTitleBar("Henge no Jutsu: Transform into...", () => TryClose())
                .BeginChildElements(bg);

            double y = 40;
            if (creatureName != null)
            {
                compo.AddButton("Creature: " + creatureName, () => Pick("creature"), ElementBounds.Fixed(0, y, w, 32));
                y += 40;
            }
            if (blockName != null)
            {
                compo.AddButton("Object: " + blockName, () => Pick("block"), ElementBounds.Fixed(0, y, w, 32));
                y += 40;
            }
            compo.AddButton("Cancel", () => TryClose(), ElementBounds.Fixed(0, y, w, 28), EnumButtonStyle.Small);

            SingleComposer = compo.EndChildElements().Compose();
            base.OnGuiOpened();
        }

        bool Pick(string kind)
        {
            onPick(kind);
            TryClose();
            return true;
        }
    }
}











namespace ShinobiArts
{
    /// <summary>Shōgenzō fake block: a block-looking entity that vanishes when its time runs out.
    /// Creatures ignore it (it's not a real block); walking into it shows it's fake.</summary>
    public class EntityIllusionBlock : Vintagestory.API.Common.Entities.Entity
    {
        public const string ClassName = "ShinobiIllusionBlock";
        public const string RendererName = "ShinobiIllusionBlock";
        public long ExpireMs;
        public long CasterId;

        public override bool StoreWithChunk => false;
        public override bool ApplyGravity => false;
        public override bool IsInteractable => false;

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (World.Side != Vintagestory.API.Common.EnumAppSide.Server || !Alive) return;
            if (World.ElapsedMilliseconds > ExpireMs || World.GetEntityById(CasterId) == null)
                Die(Vintagestory.API.Common.EnumDespawnReason.Expire);
        }

        public override bool ReceiveDamage(Vintagestory.API.Common.DamageSource damageSource, float damage)
        {
            // Hitting an illusion passes straight through it and breaks it.
            if (World.Side == Vintagestory.API.Common.EnumAppSide.Server) Die(Vintagestory.API.Common.EnumDespawnReason.Removed);
            return false;
        }
    }

    /// <summary>Draws an illusion block, but not for a player standing inside it (they've seen through it).</summary>
    public class IllusionBlockRenderer : BlockDisguiseRenderer
    {
        public IllusionBlockRenderer(Vintagestory.API.Common.Entities.Entity entity, Vintagestory.API.Client.ICoreClientAPI api) : base(entity, api) { }

        public override void DoRender3DOpaque(float dt, bool isShadowPass)
        {
            var me = capi.World.Player?.Entity;
            if (me != null)
            {
                double dx = Math.Abs(me.Pos.X - entity.Pos.X), dz = Math.Abs(me.Pos.Z - entity.Pos.Z);
                double dy = me.Pos.Y - entity.Pos.Y;
                if (dx < 0.5 + 0.3 && dz < 0.5 + 0.3 && dy > -1.85 && dy < 1.0) return;
            }
            base.DoRender3DOpaque(dt, isShadowPass);
        }
    }
}
