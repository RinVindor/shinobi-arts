using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>One vision jutsu: night vision and life-sensing range by proficiency, its drain and XP, and its eye texture.</summary>
    public class VisionMode
    {
        public string Code;

        public System.Func<ShinobiConfig, float> NightVisionAtBeginner = (ShinobiConfig _) => 0f;

        public System.Func<ShinobiConfig, float> NightVisionAtMaster = (ShinobiConfig _) => 0f;

        public System.Func<ShinobiConfig, float> SenseRangeAtBeginner;

        public System.Func<ShinobiConfig, float> SenseRangeAtMaster;

        public System.Func<ShinobiConfig, float> ChakraPerSecond;

        public System.Func<ShinobiConfig, float> XpPerSecond;

        public string Skill;

        public string EyeTexture;

        /// <summary>True for modes that highlight living creatures around the user.</summary>
        public bool SensesLife => SenseRangeAtBeginner != null;
    }

    /// <summary>The vision jutsu (Owl's Eyes, Cat's Eyes, Byakugan, Sharingan): definitions and per-player values.</summary>
    public static class VisionJutsu
    {
        public const string OwlEyes = "fukurougan";

        public const string CatEyes = "nekonome";

        public const string Byakugan = "byakugan";

        public const string Sharingan = "sharingan";

        public static readonly VisionMode[] Modes = new VisionMode[4]
        {
            new VisionMode
            {
                Code = OwlEyes,
                Skill = SkillSystem.Ninjutsu,
                NightVisionAtBeginner = (ShinobiConfig c) => c.OwlEyesNightVisionAtBeginner,
                NightVisionAtMaster = (ShinobiConfig c) => c.OwlEyesNightVisionAtMaster,
                ChakraPerSecond = (ShinobiConfig c) => c.OwlEyesChakraPerSecond,
                XpPerSecond = (ShinobiConfig c) => c.OwlEyesXpPerSecond
            },
            new VisionMode
            {
                Code = CatEyes,
                Skill = SkillSystem.Ninjutsu,
                NightVisionAtBeginner = (ShinobiConfig c) => c.CatEyesNightVisionAtBeginner,
                NightVisionAtMaster = (ShinobiConfig c) => c.CatEyesNightVisionAtMaster,
                ChakraPerSecond = (ShinobiConfig c) => c.CatEyesChakraPerSecond,
                XpPerSecond = (ShinobiConfig c) => c.CatEyesXpPerSecond
            },
            new VisionMode
            {
                Code = Byakugan,
                Skill = SkillSystem.Ninjutsu,
                NightVisionAtBeginner = (ShinobiConfig c) => c.ByakuganNightVisionAtBeginner,
                NightVisionAtMaster = (ShinobiConfig c) => c.ByakuganNightVisionAtMaster,
                SenseRangeAtBeginner = (ShinobiConfig c) => c.ByakuganRangeAtBeginner,
                SenseRangeAtMaster = (ShinobiConfig c) => c.ByakuganRangeAtMaster,
                ChakraPerSecond = (ShinobiConfig c) => c.ByakuganChakraPerSecond,
                XpPerSecond = (ShinobiConfig c) => c.ByakuganXpPerSecond,
                EyeTexture = "shinobiarts:textures/doujutsu/byakugan-eyes.png"
            },
            new VisionMode
            {
                Code = Sharingan,
                Skill = SkillSystem.Ninjutsu,
                ChakraPerSecond = (ShinobiConfig c) => c.SharinganChakraPerSecond,
                XpPerSecond = (ShinobiConfig c) => c.SharinganXpPerSecond,
                EyeTexture = "shinobiarts:textures/doujutsu/sharingan-eyes.png"
            }
        };

        public static bool Is(string code) => Modes.Any(m => m.Code == code);
        public static VisionMode Get(string code) => Modes.FirstOrDefault(m => m.Code == code);

        /// <summary>The vision this player has on right now, or null.</summary>
        public static VisionMode Active(Entity e) => Modes.FirstOrDefault(m => AbilitySystem.IsActive(e, m.Code));

        public static IEnumerable<JutsuInfo> CatalogEntries()
        {
            yield return new JutsuInfo
            {
                Code = OwlEyes,
                English = "Owl's Eyes",
                Romaji = "Fukurōgan",
                Rank = "D",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true
            };
            yield return new JutsuInfo
            {
                Code = CatEyes,
                English = "Cat's Eyes",
                Romaji = "Neko no Me",
                Rank = "C",
                Skill = SkillSystem.Ninjutsu,
                NeedsSeals = true
            };
            yield return new JutsuInfo
            {
                Code = Byakugan,
                English = "White Eye",
                Romaji = "Byakugan",
                Rank = "B",
                Skill = SkillSystem.Ninjutsu
            };
            yield return new JutsuInfo
            {
                Code = Sharingan,
                English = "Copy Wheel Eye",
                Romaji = "Sharingan",
                Rank = "B",
                Skill = SkillSystem.Ninjutsu
            };
        }

        public static IEnumerable<NinjaAbility> AbilityEntries()
        {
            yield return new NinjaAbility
            {
                Code = OwlEyes,
                Name = "Owl's Eyes",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 2,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 0
            };
            yield return new NinjaAbility
            {
                Code = CatEyes,
                Name = "Cat's Eyes",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 5,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 0
            };
            yield return new NinjaAbility
            {
                Code = Byakugan,
                Name = "Byakugan",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 0,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 0,
                Bloodline = "byakugan"
            };
            yield return new NinjaAbility
            {
                Code = Sharingan,
                Name = "Sharingan",
                Skill = SkillSystem.Ninjutsu,
                UnlockLevel = 0,
                Kind = AbilityKind.Continuous,
                DefaultSlot = 0,
                Bloodline = "sharingan"
            };
        }

        public static string Improves(string code)
        {
            return code switch
            {
                OwlEyes => "see better in the dark, lower chakra drain; seals become automatic at Adept",
                CatEyes => "see better in the dark, lower chakra drain; seals become automatic at Adept",
                Byakugan => "sees further, lower chakra drain",
                Sharingan => "dodges more often, copies jutsu faster by watching, lower chakra drain",
                _ => null,
            };
        }

        /// <summary>Proficiency progress from 0 (beginner) to 1 (master).</summary>
        static float T(Entity e, string code) => ProficiencySystem.GetTier(e, code) / (float)(ProficiencySystem.TierNames.Length - 1);

        public static float NightVision(ShinobiConfig cfg, Entity e, VisionMode m)
        {
            float a = m.NightVisionAtBeginner(cfg), b = m.NightVisionAtMaster(cfg);
            return Math.Clamp(a + (b - a) * T(e, m.Code), 0f, 1f);
        }

        public static float SenseRange(ShinobiConfig cfg, Entity e, VisionMode m)
        {
            if (!m.SensesLife) return 0f;
            float a = m.SenseRangeAtBeginner(cfg), b = m.SenseRangeAtMaster(cfg);
            return Math.Max(0f, a + (b - a) * T(e, m.Code));
        }

        public static float DrainPerSecond(ShinobiConfig cfg, Entity e, string code)
        {
            var m = Get(code);
            return m == null ? 0f : m.ChakraPerSecond(cfg) * ProficiencySystem.CostMul(e, code) * PerkSystem.BranchCostMul(e, m.Skill)
                * PerkSystem.TagCostMul(e, code); // Technique Focus: Doujutsu
        }

        public static float XpPerSecond(ShinobiConfig cfg, string code) => Get(code)?.XpPerSecond(cfg) ?? 0f;
    }

    /// <summary>Client side of the vision jutsu: night vision, highlighting sensed creatures, and the Byakugan target readout.</summary>
    public class VisionSystem : ModSystem, IRenderer, IDisposable
    {
        private const int HighlightSlot = 7342;

        private static ShinobiConfig cfg;

        private ICoreClientAPI capi;

        private float strength;

        private bool registered;

        private long senseListener;

        private ByakuganHud hud;

        private bool highlighting;

        private int lastHash;

        // The game's night vision device sets the value at order 0 each frame; we run just after.
        public double RenderOrder => 0.5;
        public int RenderRange => 1;

        public override double ExecuteOrder() => 0.08;
        public override bool ShouldLoad(EnumAppSide forSide) => forSide == EnumAppSide.Client;

        public override void Start(ICoreAPI api)
        {
            cfg = api.ModLoader.GetModSystem<ChakraSystem>().Config;
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;
            api.Event.RegisterGameTickListener(Update, 250);
            senseListener = api.Event.RegisterGameTickListener(SenseTick, Math.Max(100, (int)(cfg.ByakuganScanSeconds * 1000)));
        }

        void Update(float dt)
        {
            var e = capi.World.Player?.Entity;
            var mode = e != null && e.Alive ? VisionJutsu.Active(e) : null;
            strength = mode == null ? 0f : VisionJutsu.NightVision(cfg, e, mode);

            if (strength > 0f && !registered)
            {
                capi.Event.RegisterRenderer(this, EnumRenderStage.Before, "shinobiarts-vision");
                registered = true;
            }
            else if (strength <= 0f && registered)
            {
                capi.Event.UnregisterRenderer(this, EnumRenderStage.Before);
                registered = false; // the game puts its own value back next frame
            }
        }

        public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
        {
            var u = capi.Render.ShaderUniforms;
            if (u.NightVisionStrength < strength) u.NightVisionStrength = strength;
        }

        /// <summary>Highlights the creatures the active vision (or the Shikyaku scent) senses, and shows the one looked at.</summary>
        private void SenseTick(float dt)
        {
            IClientPlayer player = capi.World.Player;
            EntityPlayer me = player?.Entity;
            if (me == null)
            {
                return;
            }
            VisionMode mode = (me.Alive ? VisionJutsu.Active(me) : null);
            // Without a life-sensing vision, the Shikyaku scent senses creatures instead.
            bool byScent = (mode == null || !mode.SensesLife) && me.Alive && AbilitySystem.IsActive(me, ClanJutsu.Shikyaku);
            if ((mode == null || !mode.SensesLife) && !byScent)
            {
                if (highlighting)
                {
                    ClearHighlight(player);
                }
                hud?.Show(null);
                return;
            }
            float range = (byScent ? ClanJutsu.ScentRange(cfg, me) : VisionJutsu.SenseRange(cfg, me, mode));
            Entity[] sensed = capi.World.GetEntitiesAround(me.Pos.XYZ, range, range, (Entity other) => other != me && other.Alive && other.IsCreature && other.Pos.DistanceTo(me.Pos.XYZ) <= range);
            List<BlockPos> blocks = new List<BlockPos>();
            List<int> colors = new List<int>();
            // Hash of the highlighted blocks and colours, so the highlight is only resent when it changes.
            int hash = 17;
            foreach (Entity creature in sensed)
            {
                int color = (byScent ? ColorUtil.ColorFromRgba(255, 170, 40, cfg.ByakuganGlowAlpha) : SenseColor(creature));
                // Highlight every block the creature's collision box touches.
                Cuboidf box = creature.CollisionBox;
                double x = creature.Pos.X;
                double y = creature.Pos.Y;
                double z = creature.Pos.Z;
                int minX = (int)Math.Floor(x + (box?.X1 ?? -0.3));
                int maxX = (int)Math.Floor(x + (box?.X2 ?? 0.3) - 0.001);
                int minY = (int)Math.Floor(y + (box?.Y1 ?? 0f));
                int maxY = (int)Math.Floor(y + (box?.Y2 ?? 1f) - 0.001);
                int minZ = (int)Math.Floor(z + (box?.Z1 ?? -0.3));
                int maxZ = (int)Math.Floor(z + (box?.Z2 ?? 0.3) - 0.001);
                for (int bx = minX; bx <= maxX; bx++)
                {
                    for (int by = minY; by <= maxY; by++)
                    {
                        for (int bz = minZ; bz <= maxZ; bz++)
                        {
                            blocks.Add(new BlockPos(bx, by, bz));
                            colors.Add(color);
                            hash = (hash * 31 + bx * 73856093) ^ (by * 19349663) ^ (bz * 83492791) ^ color;
                        }
                    }
                }
            }
            if (!highlighting || hash != lastHash)
            {
                capi.World.HighlightBlocks(player, HighlightSlot, blocks, colors);
                highlighting = true;
                lastHash = hash;
            }
            if (byScent)
            {
                hud?.Show(null);
                return;
            }
            if (hud == null)
            {
                hud = new ByakuganHud(capi);
            }
            hud.Show(Describe(LookedAt(me, sensed)));
        }

        /// <summary>Life force (creatures, green to red by health) or chakra (players, dim to bright blue).</summary>
        static int SenseColor(Entity x)
        {
            int a = cfg.ByakuganGlowAlpha;
            if (x is EntityPlayer)
            {
                float max = ChakraSystem.GetMax(x);
                float f = max > 0 ? Math.Clamp(ChakraSystem.GetCurrent(x) / max, 0f, 1f) : 0f;
                return ColorUtil.ColorFromRgba((int)(40 + 120 * f), (int)(90 + 140 * f), 255, a);
            }
            float hf = HealthFraction(x);
            return ColorUtil.ColorFromRgba((int)(255 * Math.Min(1f, 2f * (1f - hf))), (int)(255 * Math.Min(1f, 2f * hf)), 60, a);
        }

        static (float cur, float max)? Health(Entity x)
        {
            var t = x.WatchedAttributes.GetTreeAttribute("health");
            if (t == null) return null;
            float max = t.GetFloat("maxhealth", t.GetFloat("basemaxhealth", 0f));
            return max > 0 ? (t.GetFloat("currenthealth"), max) : null;
        }

        static float HealthFraction(Entity x)
        {
            var h = Health(x);
            return h.HasValue ? Math.Clamp(h.Value.cur / h.Value.max, 0f, 1f) : 1f;
        }

        /// <summary>The sensed entity closest to the centre of view (within a few degrees).</summary>
        static Entity LookedAt(EntityPlayer me, Entity[] seen)
        {
            var eye = me.Pos.XYZ.Add(me.LocalEyePos);
            var view = me.Pos.GetViewVector().ToVec3d().Normalize();
            Entity best = null;
            double bestCos = Math.Cos(cfg.ByakuganFocusDegrees * Math.PI / 180);
            foreach (var x in seen)
            {
                var to = x.Pos.XYZ.Add(0, (x.CollisionBox?.Y2 ?? 1) / 2, 0).Sub(eye);
                double len = to.Length();
                if (len < 0.01) continue;
                double cos = to.Dot(view) / len;
                if (cos > bestCos) { bestCos = cos; best = x; }
            }
            return best;
        }

        /// <summary>HUD line for the looked-at entity: name, health, and chakra for players.</summary>
        private static string Describe(Entity x)
        {
            if (x == null)
            {
                return null;
            }
            StringBuilder line = new StringBuilder(x.GetName() ?? "Creature");
            var health = Health(x);
            if (health.HasValue)
            {
                StringBuilder lifeTarget = line;
                var lifeText = new StringBuilder.AppendInterpolatedStringHandler(13, 2, lifeTarget);
                lifeText.AppendLiteral("  ·  life ");
                lifeText.AppendFormatted(health.Value.cur, "0.#");
                lifeText.AppendLiteral(" / ");
                lifeText.AppendFormatted(health.Value.max, "0.#");
                lifeTarget.Append(ref lifeText);
            }
            if (x is EntityPlayer && ChakraSystem.GetMax(x) > 0f)
            {
                StringBuilder chakraTarget = line;
                var chakraText = new StringBuilder.AppendInterpolatedStringHandler(15, 2, chakraTarget);
                chakraText.AppendLiteral("  ·  chakra ");
                chakraText.AppendFormatted(ChakraSystem.GetCurrent(x), "0");
                chakraText.AppendLiteral(" / ");
                chakraText.AppendFormatted(ChakraSystem.GetMax(x), "0");
                chakraTarget.Append(ref chakraText);
            }
            return line.ToString();
        }

        void ClearHighlight(IPlayer player)
        {
            capi.World.HighlightBlocks(player, HighlightSlot, new List<BlockPos>(), new List<int>(), EnumHighlightBlocksMode.Absolute, EnumHighlightShape.Arbitrary);
            highlighting = false;
        }

        public override void Dispose()
        {
            if (registered && capi != null) capi.Event.UnregisterRenderer(this, EnumRenderStage.Before);
            registered = false;
            hud?.TryClose();
        }
    }

    /// <summary>Small HUD line under the crosshair that names the entity the Byakugan is focused on.</summary>
    public class ByakuganHud : HudElement
    {
        private string shown;

        public override string ToggleKeyCombinationCode => null;
        public override bool Focusable => false;

        public ByakuganHud(ICoreClientAPI capi) : base(capi)
        {
            var bounds = ElementBounds.Fixed(EnumDialogArea.CenterBottom, 0, -150, 500, 24);
            var textBounds = ElementBounds.Fixed(0, 0, 500, 24);
            bounds.WithChild(textBounds);
            SingleComposer = capi.Gui.CreateCompo("shinobiarts-byakugan", bounds)
                .AddDynamicText("", CairoFont.WhiteSmallText().WithOrientation(EnumTextOrientation.Center), textBounds, "text")
                .Compose();
        }
        public override bool ShouldReceiveKeyboardEvents() => false;

        public void Show(string text)
        {
            if (text == shown) return;
            shown = text;
            if (string.IsNullOrEmpty(text)) { if (IsOpened()) TryClose(); return; }
            SingleComposer.GetDynamicText("text").SetNewText(text);
            if (!IsOpened()) TryOpen();
        }
    }
}
