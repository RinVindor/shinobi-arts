using System;
using System.Text;
using Cairo;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ShinobiArts
{
    /// <summary>
    /// Ninja gear: leg weights, mesh armour, flash bombs (with the client's white-out overlay), pills and makibishi.
    /// </summary>
    public class NinjaGearSystem : ModSystem
    {
        public const string FlashSecsAttr = "shinobiarts:flashsecs";

        public const string FlashSeqAttr = "shinobiarts:flashseq";

        /// <summary>Damage mesh armour takes off each slashing or piercing hit.</summary>
        public const float MeshArmorFlat = 1f;

        private ICoreClientAPI capi;

        private FlashOverlay overlay;

        private long tickId;

        private int lastSeq = -1;

        private double flashTotal;

        private double flashEndsAt;

        static NinjaToolsConfig Cfg => NinjaToolsSystem.Config;

        public override double ExecuteOrder() => 0.11;

        public override void Start(ICoreAPI api)
        {
            api.RegisterItemClass("ShinobiPill", typeof(ItemShinobiPill));
            api.RegisterBlockClass("ShinobiMakibishi", typeof(BlockMakibishi));
            api.RegisterEntity("ShinobiFlashBomb", typeof(EntityFlashBomb));
            api.RegisterCollectibleBehaviorClass("ShinobiHitaiateSymbol", typeof(BehaviorHitaiateSymbol));
        }

        /// <summary>True when a player wears an item marked shinobiLegWeights in a character slot.</summary>
        public static bool WearsLegWeights(Entity e)
        {
            if (e is not EntityPlayer { Player: var player })
            {
                return false;
            }
            IInventory gear = player?.InventoryManager?.GetOwnInventory("character");
            if (gear == null)
            {
                return false;
            }
            foreach (ItemSlot slot in gear)
            {
                if (slot != null && slot.Itemstack?.ItemAttributes?["shinobiLegWeights"].AsBool() == true)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>True when a player wears an item marked shinobiMeshArmor in a character slot.</summary>
        public static bool WearsMeshArmor(Entity e)
        {
            if (e is not EntityPlayer { Player: var player })
            {
                return false;
            }
            IInventory gear = player?.InventoryManager?.GetOwnInventory("character");
            if (gear == null)
            {
                return false;
            }
            foreach (ItemSlot slot in gear)
            {
                if (slot != null && slot.Itemstack?.ItemAttributes?["shinobiMeshArmor"].AsBool() == true)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>Damage left after mesh armour: slashing and piercing hits lose MeshArmorFlat, never below 0.</summary>
        public static float MeshArmorReduce(Entity e, float dmg, DamageSource src)
        {
            if (src == null || dmg <= 0f)
            {
                return dmg;
            }
            if (src.Type != EnumDamageType.SlashingAttack && src.Type != EnumDamageType.PiercingAttack)
            {
                return dmg;
            }
            if (!WearsMeshArmor(e))
            {
                return dmg;
            }
            return Math.Max(0f, dmg - MeshArmorFlat);
        }

        /// <summary>Multiplier for Taijutsu XP (1 + bonus while wearing leg weights).</summary>
        public static float TaijutsuXpMul(Entity e)
        {
            float bonus = Cfg.LegWeightsTaijutsuXpBonus;
            if (bonus <= 0f) return 1f;
            return WearsLegWeights(e) ? 1f + bonus : 1f;
        }

        /// <summary>
        /// Server: a flash bomb goes off. Players in range are blinded for a time that depends on how directly they
        /// face the flash and how close they are; other creatures stop what their AI was doing.
        /// </summary>
        public static void Flash(IServerWorldAccessor world, Vec3d at)
        {
            NinjaToolsConfig cfg = Cfg;
            float r = Math.Max(1f, cfg.FlashRadius);
            world.PlaySoundAt(new AssetLocation("game:sounds/effect/smallexplosion"), at.X, at.Y, at.Z, null, randomizePitch: false, 32f, 0.6f);
            world.SpawnParticles(new SimpleParticleProperties(60f, 80f, ColorUtil.ToRgba(255, 255, 255, 240), at.AddCopy(-0.3, -0.3, -0.3), at.AddCopy(0.3, 0.3, 0.3), new Vec3f(-4f, -2f, -4f), new Vec3f(4f, 4f, 4f), 0.35f, 0f, 0.6f, 1.4f, EnumParticleModel.Quad)
            {
                VertexFlags = 255,
                SizeEvolve = EvolvingNatFloat.create(EnumTransformFunction.LINEAR, 2f),
                OpacityEvolve = EvolvingNatFloat.create(EnumTransformFunction.QUADRATIC, -16f)
            });
            world.GetEntitiesAround(at, r, r, (Entity e) =>
            {
                if (!e.Alive || e is not EntityAgent)
                {
                    return false;
                }
                double distance = Math.Sqrt(e.Pos.XYZ.SquareDistanceTo(at));
                if (distance > r)
                {
                    return false;
                }
                if (e is EntityPlayer { Player: var player } target)
                {
                    if (player?.WorldData?.CurrentGameMode == EnumGameMode.Spectator)
                    {
                        return false;
                    }
                    // Cosine between the view direction and the direction from the eyes to the flash.
                    Vec3d eyes = target.Pos.XYZ.AddCopy(0.0, target.LocalEyePos.Y, 0.0);
                    Vec3d toFlash = at.SubCopy(eyes);
                    double toFlashLength = toFlash.Length();
                    Vec3f view = target.Pos.GetViewVector();
                    double facing = toFlashLength < 0.01 ? 1.0 : (view.X * toFlash.X + view.Y * toFlash.Y + view.Z * toFlash.Z) / toFlashLength;
                    // Looking at it: full time; side on: 60 %; facing away: 30 %. Half time at the edge of the radius.
                    float facingFactor = facing > 0.5 ? 1f : (facing > 0.0 ? 0.6f : 0.3f);
                    float distanceFactor = (float)(1.0 - 0.5 * distance / r);
                    float seconds = cfg.FlashSeconds * facingFactor * distanceFactor;
                    if (seconds < 0.3f)
                    {
                        return false;
                    }
                    // The client watches the sequence number, so a new flash restarts the overlay even at the same length.
                    target.WatchedAttributes.SetFloat(FlashSecsAttr, seconds);
                    target.WatchedAttributes.SetInt(FlashSeqAttr, target.WatchedAttributes.GetInt(FlashSeqAttr) + 1);
                }
                else
                {
                    e.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager?.StopTasks();
                }
                return false;
            });
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            tickId = api.Event.RegisterGameTickListener(FlashTick, 100);
            api.Event.LeaveWorld += Cleanup;
        }

        void FlashTick(float dt)
        {
            var e = capi.World.Player?.Entity;
            if (e == null) return;
            int seq = e.WatchedAttributes.GetInt(FlashSeqAttr);
            double now = capi.World.ElapsedMilliseconds / 1000.0;
            if (lastSeq < 0) lastSeq = seq; // don't replay an old flash after joining
            if (seq != lastSeq)
            {
                lastSeq = seq;
                flashTotal = Math.Max(0.3, e.WatchedAttributes.GetFloat(FlashSecsAttr));
                flashEndsAt = now + flashTotal;
            }

            if (now >= flashEndsAt)
            {
                if (overlay?.IsOpened() == true) overlay.TryClose();
                return;
            }
            // Full white for the first half, then fades out.
            double left = (flashEndsAt - now) / flashTotal;
            float alpha = (float)Math.Min(1.0, left * 2.0);
            overlay ??= new FlashOverlay(capi);
            overlay.Show(alpha);
        }

        void Cleanup()
        {
            if (tickId != 0) capi?.Event.UnregisterGameTickListener(tickId);
            tickId = 0;
            overlay?.TryClose();
            overlay?.Dispose();
            overlay = null;
        }

        public override void Dispose() => Cleanup();
    }

    /// <summary>Full-screen white overlay shown while the local player is blinded by a flash bomb.</summary>
    public class FlashOverlay(ICoreClientAPI capi) : HudElement(capi)
    {
        private float alpha = -1f;

        public override string ToggleKeyCombinationCode => null;
        public override bool Focusable => false;
        public override double DrawOrder => 0.011;
        public override bool ShouldReceiveKeyboardEvents() => false;
        public override bool ShouldReceiveMouseEvents() => false;

        /// <summary>Shows the overlay at an opacity; recomposes only when the opacity changes noticeably.</summary>
        public void Show(float a)
        {
            a = (float)Math.Round(a, 2);
            if (Math.Abs(a - alpha) < 0.02f && IsOpened()) return;
            alpha = a;
            Compose();
            if (!IsOpened()) TryOpen();
        }

        void Compose()
        {
            SingleComposer?.Dispose();
            SingleComposer = capi.Gui.CreateCompo("shinobiarts-flash", ElementBounds.Fill)
                .AddStaticCustomDraw(ElementBounds.Fill, Draw)
                .Compose();
        }

        void Draw(Context ctx, ImageSurface surface, ElementBounds b)
        {
            ctx.SetSourceRGBA(1, 1, 0.97, Math.Max(0, Math.Min(1, alpha)));
            ctx.Rectangle(0, 0, b.OuterWidth, b.OuterHeight);
            ctx.Fill();
        }

        public override bool TryClose()
        {
            alpha = -1f;
            return base.TryClose();
        }
    }

    /// <summary>Thrown flash bomb: goes off when it hits something, sticks, or after 4 seconds.</summary>
    public class EntityFlashBomb : EntityProjectile
    {
        private bool popped;

        private long spawnedMs;

        public override void Initialize(EntityProperties properties, ICoreAPI api, long InChunkIndex3d)
        {
            base.Initialize(properties, api, InChunkIndex3d);
            spawnedMs = World.ElapsedMilliseconds;
        }

        public override void OnGameTick(float dt)
        {
            base.OnGameTick(dt);
            if (popped || !Alive || World.Side != EnumAppSide.Server) return;
            if (Stuck || EntityHit || World.ElapsedMilliseconds - spawnedMs > 4000) Pop();
        }

        protected override void ImpactOnEntity(Entity target)
        {
            if (World.Side == EnumAppSide.Server && !popped)
            {
                EntityHit = true;
                Pop();
                return;
            }
            base.ImpactOnEntity(target);
        }

        void Pop()
        {
            if (popped || World is not IServerWorldAccessor sworld) return;
            popped = true;
            NinjaGearSystem.Flash(sworld, Pos.XYZ.AddCopy(0, 0.4, 0));
            Die(EnumDespawnReason.Death);
        }

        public override bool CanCollect(Entity byEntity) => false;

        public override ItemStack OnCollected(Entity byEntity) => null;
    }

    /// <summary>Soldier pill (chakra and satiety) or blood pill (healing), each with its own cooldown.</summary>
    public class ItemShinobiPill : Item
    {
        private string kind;

        private const float EatSeconds = 0.9f;
        static NinjaToolsConfig Cfg => NinjaToolsSystem.Config;
        /// <summary>Pill kind from the item attributes: "soldier" or "blood".</summary>
        public string Kind => kind ??= Attributes?["pill"].AsString("soldier") ?? "soldier";

        public override string GetHeldTpUseAnimation(ItemSlot activeHotbarSlot, Entity byEntity) => "eat";

        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (!firstEvent) return;
            if (byEntity.Controls.ShiftKey && blockSel != null)
            {
                base.OnHeldInteractStart(slot, byEntity, blockSel, entitySel, firstEvent, ref handling);
                return;
            }
            handling = EnumHandHandling.PreventDefault;
        }

        public override bool OnHeldInteractStep(float secondsUsed, ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel)
        {
            return secondsUsed < EatSeconds + 0.1f;
        }

        public override void OnHeldInteractStop(float secondsUsed, ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel)
        {
            if (secondsUsed < EatSeconds || slot.Empty || byEntity.World.Side != EnumAppSide.Server) return;

            var sp = (byEntity as EntityPlayer)?.Player as IServerPlayer;
            string cdKey = "shinobiarts:pill-" + Kind;
            long now = byEntity.World.ElapsedMilliseconds;
            float cd = Kind == "blood" ? Cfg.BloodPillCooldownSeconds : Cfg.SoldierPillCooldownSeconds;
            long last = byEntity.Attributes.GetLong(cdKey, -1000000);
            if (!TestMode.On(byEntity) && now - last < cd * 1000)
            {
                int left = (int)Math.Ceiling(cd - (now - last) / 1000.0);
                sp?.SendIngameError("shinobiarts-pillcd", Lang.Get("shinobiarts:pill-cooldown", left));
                return;
            }
            byEntity.Attributes.SetLong(cdKey, now);

            if (Kind == "blood")
            {
                byEntity.ReceiveDamage(new DamageSource { Source = EnumDamageSource.Internal, Type = EnumDamageType.Heal }, Cfg.BloodPillHeal);
            }
            else
            {
                var chakra = byEntity.World.Api.ModLoader.GetModSystem<ChakraSystem>();
                chakra?.Restore(byEntity, ChakraSystem.GetMax(byEntity) * Cfg.SoldierPillChakraFraction);
                if (Cfg.SoldierPillSatiety > 0) byEntity.ReceiveSaturation(Cfg.SoldierPillSatiety, EnumFoodCategory.Grain);
            }

            byEntity.World.PlaySoundAt(new AssetLocation("game:sounds/player/eat"), byEntity, (byEntity as EntityPlayer)?.Player, true, 16);
            slot.TakeOut(1);
            slot.MarkDirty();
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            var cfg = Cfg;
            if (Kind == "blood") dsc.AppendLine(Lang.Get("shinobiarts:pill-blood-info", cfg.BloodPillHeal, cfg.BloodPillCooldownSeconds));
            else dsc.AppendLine(Lang.Get("shinobiarts:pill-soldier-info", (int)Math.Round(cfg.SoldierPillChakraFraction * 100), cfg.SoldierPillSatiety, cfg.SoldierPillCooldownSeconds));
        }

        public override WorldInteraction[] GetHeldInteractionHelp(ItemSlot inSlot)
        {
            return new[] { new WorldInteraction { ActionLangCode = "shinobiarts:heldhelp-swallow", MouseButton = EnumMouseButton.Right } };
        }
    }

    /// <summary>Caltrops: need solid ground, and hurt creatures that walk over them without sneaking.</summary>
    public class BlockMakibishi : Block
    {
        private const string LastHitAttr = "shinobiarts:makibishiMs";

        public override bool CanPlaceBlock(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel, ref string failureCode)
        {
            if (!base.CanPlaceBlock(world, byPlayer, blockSel, ref failureCode)) return false;
            var below = world.BlockAccessor.GetBlock(blockSel.Position.DownCopy());
            if (below == null || !below.SideSolid[BlockFacing.UP.Index])
            {
                failureCode = "requiresolidground";
                return false;
            }
            return true;
        }

        public override void OnNeighbourBlockChange(IWorldAccessor world, BlockPos pos, BlockPos neibpos)
        {
            base.OnNeighbourBlockChange(world, pos, neibpos);
            if (world.Side != EnumAppSide.Server || !neibpos.Equals(pos.DownCopy())) return;
            var below = world.BlockAccessor.GetBlock(neibpos);
            if (below == null || !below.SideSolid[BlockFacing.UP.Index]) world.BlockAccessor.BreakBlock(pos, null);
        }

        public override void OnEntityInside(IWorldAccessor world, Entity entity, BlockPos pos)
        {
            base.OnEntityInside(world, entity, pos);
            // Only living creatures standing on the block itself, not jumping over it.
            if (world.Side != EnumAppSide.Server || entity is not EntityAgent { Alive: true } agent || entity.Pos.Y - pos.Y > 0.3)
            {
                return;
            }
            // Sneaking steps carefully between the spikes.
            EntityControls controls = agent.ServerControls;
            if (controls != null && controls.Sneak)
            {
                return;
            }
            if (entity is EntityPlayer { Player: var player })
            {
                EnumGameMode? mode = player?.WorldData?.CurrentGameMode;
                if (mode == EnumGameMode.Creative || mode == EnumGameMode.Spectator)
                {
                    return;
                }
            }
            NinjaToolsConfig config = NinjaToolsSystem.Config;
            long now = world.ElapsedMilliseconds;
            long lastHit = entity.Attributes.GetLong(LastHitAttr, -100000L);
            // At most one hit per MakibishiHitIntervalSeconds for each creature.
            if (!(now - lastHit < config.MakibishiHitIntervalSeconds * 1000f))
            {
                entity.Attributes.SetLong(LastHitAttr, now);
                entity.ReceiveDamage(new DamageSource
                {
                    Source = EnumDamageSource.Block,
                    SourceBlock = this,
                    SourcePos = pos.ToVec3d().Add(0.5, 0.0, 0.5),
                    Type = EnumDamageType.PiercingAttack,
                    DamageTier = 1
                }, config.MakibishiDamage);
            }
        }

        public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer forPlayer)
        {
            return base.GetPlacedBlockInfo(world, pos, forPlayer) + Lang.Get("shinobiarts:makibishi-info");
        }

        public override void GetHeldItemInfo(ItemSlot inSlot, StringBuilder dsc, IWorldAccessor world, bool withDebugInfo)
        {
            base.GetHeldItemInfo(inSlot, dsc, world, withDebugInfo);
            dsc.AppendLine(Lang.Get("shinobiarts:makibishi-info"));
        }
    }
}
