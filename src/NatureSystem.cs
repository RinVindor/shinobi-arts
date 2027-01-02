using System;
using System.Collections.Generic;
using System.Linq;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace ShinobiArts
{
    /// <summary>Sent by a client to pick their first (permanent) nature.</summary>
    [ProtoContract]
    public class ChooseNaturePacket
    {
        [ProtoMember(1)] public string Nature;
    }

    /// <summary>One elemental nature.</summary>
    public class NatureDef
    {
        public string Code;
        public string Name;
        /// <summary>English name of this nature's Elemental Beatdown rank one jutsu (the old bolt key was removed in 0.64.0).</summary>
        public string BoltName;
        public string Description;
        /// <summary>The nature this one beats (wins clashes, bonus damage).</summary>
        public string Beats;
        /// <summary>Text colour for menus, RGBA 0..1.</summary>
        public double[] Color;
        /// <summary>Where to meditate to attune to this nature.</summary>
        public string AttuneHint;
    }

    /// <summary>
    /// A combined nature made from two or more basic ones (bloodline abilities).
    /// Planned for a later update; the data shape is here so saves stay compatible.
    /// </summary>
    public class CombinedNatureDef
    {
        public string Code;
        public string Name;
        public string[] Requires;
    }

    /// <summary>
    /// Elemental natures. Each player picks a first nature once, permanently, right
    /// after character creation. More natures are gained later by attunement:
    /// reaching a Ninjutsu level opens a slot, then meditating near an element fills
    /// that element's attunement until it is learned.
    ///
    /// Every known nature is usable at the same time (since 0.63.2 there is no
    /// "active nature" and no switch): each nature has its own bolt ability and its
    /// own named jutsu, gated only by knowing that nature.
    ///
    /// Stored on the player in "shinobiarts:natures":
    ///   first (string), known (comma list), attune-{code} (float seconds).
    ///   Saves from before 0.63.2 may still hold an unused "active" string.
    /// </summary>
    public class NatureSystem : ModSystem
    {
        public const string AttrKey = "shinobiarts:natures";

        public const string Fire = "fire", Water = "water", Earth = "earth", Wind = "wind", Lightning = "lightning";

        public static readonly NatureDef[] Natures =
        {
            new NatureDef { Code = Fire, Name = "Fire", BoltName = "Grand Fireball", Beats = Wind,
                Color = new[] { 1.0, 0.55, 0.2, 1 }, AttuneHint = "next to fire or lava",
                Description = "Aggressive and destructive. Fire jutsu burn their targets." },
            new NatureDef { Code = Water, Name = "Water", BoltName = "Crushing Water Wave", Beats = Fire,
                Color = new[] { 0.35, 0.65, 1.0, 1 }, AttuneHint = "beside water",
                Description = "Flowing and controlling. Water jutsu shove enemies back and slow them." },
            new NatureDef { Code = Earth, Name = "Earth", BoltName = "Mud Wave", Beats = Water,
                Color = new[] { 0.75, 0.6, 0.4, 1 }, AttuneHint = "deep underground, away from the sky",
                Description = "Heavy and steady. Earth jutsu hit hardest and stagger." },
            new NatureDef { Code = Wind, Name = "Wind", BoltName = "Tornado Slicer", Beats = Lightning,
                Color = new[] { 0.6, 0.95, 0.7, 1 }, AttuneHint = "high on a mountain",
                Description = "Swift and sharp. Wind jutsu reach far and cut." },
            new NatureDef { Code = Lightning, Name = "Lightning", BoltName = "Static Burst", Beats = Earth,
                Color = new[] { 0.85, 0.85, 1.0, 1 }, AttuneHint = "outside in a heavy storm",
                Description = "Fast and piercing. Lightning jutsu strike almost instantly and stun." },
        };

        /// <summary>Combined natures for a later update (none playable yet).</summary>
        public static readonly CombinedNatureDef[] CombinedNatures = Array.Empty<CombinedNatureDef>();

        public static NatureDef Get(string code) => Natures.FirstOrDefault(n => n.Code == code);

        static ITreeAttribute Tree(Entity e) => e?.WatchedAttributes.GetTreeAttribute(AttrKey);

        public static string GetFirst(Entity e) => Tree(e)?.GetString("first");
        /// <summary>
        /// The nature a player is defended by for nature advantage (a jutsu whose nature
        /// beats this one deals bonus damage to them). This is their first, innate nature.
        /// </summary>
        public static string GetPrimary(Entity e) => GetFirst(e);
        public static float GetAttunement(Entity e, string code) => Tree(e)?.GetFloat("attune-" + code) ?? 0f;

        public static List<string> GetKnown(Entity e)
        {
            string s = Tree(e)?.GetString("known");
            return string.IsNullOrEmpty(s) ? new List<string>() : s.Split(',').Where(x => x.Length > 0).ToList();
        }

        /// <summary>Natures given by a nature Kekkei Genkai (tree "bloodline"); they don't use a Ninjutsu level slot.</summary>
        public static List<string> GetBloodlineNatures(Entity e)
        {
            string s = Tree(e)?.GetString("bloodline");
            return string.IsNullOrEmpty(s) ? new List<string>() : s.Split(',').Where(x => x.Length > 0).ToList();
        }

        /// <summary>Known natures that use a slot (first + attuned), i.e. not given by a bloodline.</summary>
        public static int SlotNatureCount(Entity e)
        {
            var given = GetBloodlineNatures(e);
            string first = GetFirst(e);
            return GetKnown(e).Count(n => n == first || !given.Contains(n));
        }

        public static bool Beats(string attacker, string defender) => Get(attacker)?.Beats == defender;

        /// <summary>How many natures a player may know at their Ninjutsu level.</summary>
        public int AllowedCount(Entity e)
        {
            int lvl = SkillSystem.GetLevel(e, SkillSystem.Ninjutsu);
            int n = 1;
            if (lvl >= Config.SecondNatureNinjutsuLevel) n++;
            if (lvl >= Config.ThirdNatureNinjutsuLevel) n++;
            return n;
        }

        ShinobiConfig Config => chakra.Config;
        ChakraSystem chakra;
        ICoreServerAPI sapi;
        ICoreClientAPI capi;
        GuiDialogChooseNature chooseDlg;

        /// <summary>
        /// The nature this client confirmed in the choice window, or null. Once set, the
        /// window never opens again this session; the choice is re-sent until the
        /// server's watched-attribute sync shows it saved.
        /// </summary>
        string confirmedNature;

        /// <summary>When the confirmed choice was last sent (client ms), or 0 if not sent yet.</summary>
        long choiceSentAtMs;

        /// <summary>How long to wait for the server to save a choice before sending it again.</summary>
        const long ChoiceResendMs = 2000;

        /// <summary>How often the client checks whether the choice window is needed.</summary>
        const int ChoiceCheckIntervalMs = 250;

        public override double ExecuteOrder() => 0.09;

        public override void Start(ICoreAPI api)
        {
            chakra = api.ModLoader.GetModSystem<ChakraSystem>();
        }

        // ---------------- Server ----------------

        public override void StartServerSide(ICoreServerAPI api)
        {
            sapi = api;
            api.Network.GetChannel(ChakraSystem.ChannelName).SetMessageHandler<ChooseNaturePacket>(OnChoose);
            surroundings = new BackgroundJob<List<Surroundings>>(api, "shinobiarts-attunement");
            api.Event.RegisterGameTickListener(OnAttunementTick, 1000);
        }

        void OnChoose(IServerPlayer player, ChooseNaturePacket packet)
        {
            var e = player.Entity;
            var nature = Get(packet?.Nature);
            if (e == null || nature == null) return;
            if (GetFirst(e) != null)
            {
                // Permanent: already chosen. Re-sync in case the client missed it.
                e.WatchedAttributes.MarkPathDirty(AttrKey);
                return;
            }

            var tree = e.WatchedAttributes.GetTreeAttribute(AttrKey) ?? new TreeAttribute();
            tree.SetString("first", nature.Code);
            tree.SetString("known", nature.Code);
            e.WatchedAttributes[AttrKey] = tree;
            e.WatchedAttributes.MarkPathDirty(AttrKey);
            sapi.Logger.Notification("[shinobiarts] {0} chose chakra nature {1}.", player.PlayerName, nature.Code);

            player.SendMessage(GlobalConstantsChat, $"Your chakra nature is {nature.Name}. At Ninjutsu {ElementalBeatdown.UnlockLevel} you can use {ElementalBeatdown.ForNature(nature.Code)?.Romaji ?? nature.BoltName}.", EnumChatType.Notification);
        }

        const int GlobalConstantsChat = 0; // general chat group

        /// <summary>Elements in the blocks around a player.</summary>
        readonly record struct Surroundings(bool Fire, bool Water);

        BackgroundJob<List<Surroundings>> surroundings;

        /// <summary>
        /// Every second: a meditating player with a free nature slot attunes to the
        /// element around them. When attunement is full, they learn that nature.
        /// </summary>
        void OnAttunementTick(float dt)
        {
            List<EntityPlayer> attuning = sapi.World.AllOnlinePlayers.Select(p => p.Entity).Where(IsAttuning).ToList();
            if (attuning.Count == 0) return;
            List<BlockPos> centers = attuning.Select(e => e.Pos.AsBlockPos).ToList();
            IBlockAccessor blocks = sapi.World.BlockAccessor;
            surroundings.Start(_ => centers.Select(center => LookAround(blocks, center)).ToList(), found =>
            {
                for (int i = 0; i < attuning.Count; i++)
                {
                    if (IsAttuning(attuning[i])) Attune(attuning[i], found[i], dt);
                }
            });
        }

        bool IsAttuning(EntityPlayer e)
            => e != null && e.Alive && ChakraSystem.IsMeditating(e) && GetFirst(e) != null && SlotNatureCount(e) < AllowedCount(e);

        void Attune(EntityPlayer e, Surroundings around, float dt)
        {
            var known = GetKnown(e);
            string element = DetectElement(e, known, around);
            if (element == null) return;

            var tree = Tree(e);
            float v = tree.GetFloat("attune-" + element) + dt;
            tree.SetFloat("attune-" + element, v);

            if (v >= Config.AttunementSecondsToLearn)
            {
                known.Add(element);
                tree.SetString("known", string.Join(",", known));
                (e.Player as IServerPlayer)?.SendMessage(GlobalConstantsChat,
                    $"You have attuned to {Get(element).Name}! Your {Get(element).Name} jutsu are now usable alongside your other natures.", EnumChatType.Notification);
            }
            e.WatchedAttributes.MarkPathDirty(AttrKey);
        }

        /// <summary>Looks for fire and water close to a spot. Runs on a background thread.</summary>
        static Surroundings LookAround(IBlockAccessor ba, BlockPos center)
        {
            bool fire = false, water = false;
            var p = new BlockPos(center.dimension);
            for (int dx = -3; dx <= 3 && !(fire && water); dx++)
                for (int dy = -2; dy <= 2; dy++)
                    for (int dz = -3; dz <= 3; dz++)
                    {
                        p.Set(center.X + dx, center.Y + dy, center.Z + dz);
                        var fluid = ba.GetBlock(p, BlockLayersAccess.Fluid);
                        if (fluid != null && fluid.IsLiquid())
                        {
                            if (WaterLiquids.IsWater(fluid)) water = true;
                            if (fluid.LiquidCode == "lava") fire = true;
                        }
                        var solid = ba.GetBlock(p, BlockLayersAccess.Solid);
                        string path = solid?.Code?.Path ?? "";
                        if (solid != null && solid.LightHsv[2] > 0
                            && (path.Contains("fire") || path.Contains("lava") || path.Contains("torch")))
                        {
                            fire = true;
                        }
                    }
            return new Surroundings(fire, water);
        }

        /// <summary>Which not-yet-known element the player's surroundings offer, if any.</summary>
        string DetectElement(EntityPlayer e, List<string> known, Surroundings around)
        {
            var ba = sapi.World.BlockAccessor;
            var center = e.Pos.AsBlockPos;
            int sun = ba.GetLightLevel(center, EnumLightLevelType.OnlySunLight);
            bool deepUnderground = sun <= 1 && center.Y < sapi.World.SeaLevel - 10;
            bool mountain = center.Y > sapi.World.SeaLevel + Config.WindAttuneHeightAboveSea;
            bool storm = false;
            if (sun >= 10)
            {
                var climate = ba.GetClimateAt(center, EnumGetClimateMode.NowValues);
                storm = climate != null && climate.Rainfall >= 0.7f;
            }

            if (around.Fire && !known.Contains(Fire)) return Fire;
            if (around.Water && !known.Contains(Water)) return Water;
            if (deepUnderground && !known.Contains(Earth)) return Earth;
            if (storm && !known.Contains(Lightning)) return Lightning;
            if (mountain && !known.Contains(Wind)) return Wind;
            return null;
        }

        // ---------------- Client ----------------

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Event.RegisterGameTickListener(CheckNeedsChoice, ChoiceCheckIntervalMs);
        }

        /// <summary>
        /// Open the choice window once the player exists, has no nature yet, has not
        /// already confirmed one, and no other window (like character creation) is open.
        /// After a confirm, send the choice and repeat it until the server has saved it.
        /// </summary>
        void CheckNeedsChoice(float dt)
        {
            var e = capi.World?.Player?.Entity;
            if (e == null || chooseDlg?.IsOpened() == true) return;
            if (ChakraSystem.GetMax(e) <= 0) return;          // player data not synced yet
            if (GetFirst(e) != null) return;                   // already chosen and saved

            if (confirmedNature != null)
            {
                if (choiceSentAtMs > 0 && capi.ElapsedMilliseconds - choiceSentAtMs < ChoiceResendMs) return;
                if (choiceSentAtMs > 0)
                {
                    capi.Logger.Notification("[shinobiarts] Chakra nature choice not saved yet, sending it again.");
                }
                choiceSentAtMs = capi.ElapsedMilliseconds;
                capi.Network.GetChannel(ChakraSystem.ChannelName).SendPacket(new ChooseNaturePacket { Nature = confirmedNature });
                return;
            }

            if (capi.OpenedGuis.Any(g => g is GuiDialog d && d.DialogType == EnumDialogType.Dialog)) return;

            chooseDlg = new GuiDialogChooseNature(capi, code => confirmedNature = code);
            chooseDlg.TryOpen();
        }
    }
}

