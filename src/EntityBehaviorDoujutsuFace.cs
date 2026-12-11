using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Client-only behaviour that adds doujutsu details to a player's face while the model is built:
    /// <list type="bullet">
    /// <item>Sharingan tomoe. On the seraph face each iris is a single skin pixel, too small to hold a
    /// pattern, so a thin disc with its own 16x16 texture goes in front of each pupil. The disc is a child
    /// of the pupil, so it follows the eyes, and the eyelids sit in front of it, so blinking covers it.</item>
    /// <item>Byakugan veins. A see-through 64x32 sheet lies just in front of the skin around the eyes,
    /// behind the eyes, brows and lids, with raised veins toward the temples and up the nose.</item>
    /// </list>
    /// <see cref="DoujutsuEyes"/> adds this behaviour to a player while a doujutsu is on, sets
    /// <see cref="Tomoe"/> and <see cref="Veins"/>, and asks the game to rebuild the model when they change.
    /// Faces without the vanilla elements simply get no extras and keep the skin recolour.
    /// </summary>
    public class EntityBehaviorDoujutsuFace : EntityBehavior
    {
        public const string Code = "shinobiarts-doujutsuface";

        /// <summary>Texture code the tomoe discs use on the model; one per tomoe count.</summary>
        const string TomoeTextureCodePrefix = "shinobiarts-sharingan-tomoe";

        /// <summary>Texture asset for each tomoe count (1 to 3), under textures/doujutsu/.</summary>
        const string TomoeTexturePathPrefix = "shinobiarts:doujutsu/sharingan-tomoe-";

        /// <summary>Pixel size of the tomoe textures (square).</summary>
        const int TomoeTextureSize = 16;

        /// <summary>Glow level of the tomoe disc (0-255), so the eye reads in dim light.</summary>
        const int DiscGlow = 96;

        /// <summary>Most tomoe a Sharingan shows.</summary>
        public const int MaxTomoe = 3;

        /// <summary>Width and height of a disc in model units; the visible eye between the lids is about 0.66 tall.</summary>
        const double DiscSize = 0.64;

        /// <summary>How far in front of the pupil's front face the disc sits, in model units.</summary>
        const double DiscGap = 0.01;

        /// <summary>Thickness of the added sheets in model units; only their front face is drawn.</summary>
        const double SheetDepth = 0.001;

        /// <summary>Texture code and asset of the Byakugan veins.</summary>
        const string VeinsTextureCode = "shinobiarts-byakugan-veins";
        const string VeinsTexturePath = "shinobiarts:doujutsu/byakugan-veins";
        const int VeinsTextureWidth = 64;
        const int VeinsTextureHeight = 32;

        /// <summary>The vein band on the front of the head, in head units: full width, from 1.0 to 3.5 up.</summary>
        const double VeinsBottom = 1.0;
        const double VeinsTop = 3.5;
        const double HeadWidth = 5.0;

        /// <summary>Front of the vein sheet: in front of the skin (0), behind the eyes (-0.01) and the brows and lids (-0.1).</summary>
        const double VeinsFront = -0.005;

        /// <summary>Vanilla seraph head element (shapes/entity/humanoid/seraph-faceless.json, 1.22.7 and 1.23.0-pre3).</summary>
        const string HeadElement = "Head";

        /// <summary>
        /// Vanilla seraph face pupil elements (shapes/entity/humanoid/seraphskinparts/face/*.json). On 1.23 the game
        /// prefixes skin part element names with "skinpart-" when it adds them to the model; 1.22 keeps them as written.
        /// </summary>
        static readonly string[] PupilElements = { "R pupil", "L pupil" };

        /// <summary>How many tomoe to draw; 0 draws none.</summary>
        public int Tomoe;

        /// <summary>Whether to draw the Byakugan veins.</summary>
        public bool Veins;

        public EntityBehaviorDoujutsuFace(Entity entity) : base(entity) { }

        public override string PropertyName() => Code;

        /// <summary>Tomoe shown for a Sharingan mastery tier: 1 at Beginner and Novice, 2 at Apprentice and Adept, 3 at Expert and Master.</summary>
        public static int TomoeForTier(int tier) => Math.Clamp(1 + (tier / 2), 1, MaxTomoe);

        public override void OnTesselation(ref Shape entityShape, string shapePathForLogging, ref bool shapeIsCloned, ref string[] willDeleteElements)
        {
            if ((Tomoe <= 0 && !Veins) || entityShape == null || entity.Api is not ICoreClientAPI capi) return;

            if (!shapeIsCloned)
            {
                entityShape = entityShape.Clone();
                shapeIsCloned = true;
            }

            if (Tomoe > 0)
            {
                string textureCode = TomoeTextureCodePrefix + Tomoe;
                if (RegisterTexture(capi, textureCode, new AssetLocation(TomoeTexturePathPrefix + Tomoe)))
                {
                    entityShape.TextureSizes[textureCode] = new[] { TomoeTextureSize, TomoeTextureSize };
                    foreach (string name in PupilElements)
                    {
                        ShapeElement pupil = FindElement(entityShape.Elements, name);
                        if (pupil != null) AddTomoeDisc(pupil, textureCode);
                    }
                }
            }

            if (Veins && RegisterTexture(capi, VeinsTextureCode, new AssetLocation(VeinsTexturePath)))
            {
                entityShape.TextureSizes[VeinsTextureCode] = new[] { VeinsTextureWidth, VeinsTextureHeight };
                ShapeElement head = FindElement(entityShape.Elements, HeadElement);
                if (head != null)
                {
                    AddSheet(head, head.Name + " byakugan veins",
                        new[] { VeinsFront - SheetDepth, VeinsBottom, 0.0 },
                        new[] { VeinsFront, VeinsTop, HeadWidth },
                        VeinsTextureCode, VeinsTextureWidth, VeinsTextureHeight, 0);
                }
            }
        }

        /// <summary>Finds an element named <paramref name="name"/>, or ending in "-" + name (a prefixed skin part element).</summary>
        static ShapeElement FindElement(ShapeElement[] elements, string name)
        {
            if (elements == null) return null;
            string suffix = "-" + name;
            foreach (ShapeElement element in elements)
            {
                string elementName = element.Name;
                if (elementName != null && (elementName.Equals(name, StringComparison.OrdinalIgnoreCase)
                    || elementName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))) return element;
                ShapeElement found = FindElement(element.Children, name);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Puts a texture into the entity atlas and the entity's texture list, as vanilla does for skin parts.</summary>
        bool RegisterTexture(ICoreClientAPI capi, string textureCode, AssetLocation path)
        {
            var textures = entity.Properties.Client.Textures;
            if (textures.TryGetValue(textureCode, out var known) && known.Baked != null) return true;
            var texture = new CompositeTexture(path);
            texture.Bake(capi.Assets);
            if (!capi.EntityTextureAtlas.GetOrInsertTexture(texture.Baked.TextureFilenames[0], out int subId, out _))
            {
                capi.Logger.Warning("[shinobiarts] Doujutsu texture {0} not found.", path);
                return false;
            }
            texture.Baked.TextureSubId = subId;
            textures[textureCode] = texture;
            return true;
        }

        /// <summary>Adds a square tomoe disc centred on the pupil, just in front of it (the face looks toward -X).</summary>
        static void AddTomoeDisc(ShapeElement pupil, string textureCode)
        {
            if (pupil.From == null || pupil.To == null) return;
            double centreY = (pupil.To[1] - pupil.From[1]) / 2.0;
            double centreZ = (pupil.To[2] - pupil.From[2]) / 2.0;
            double half = DiscSize / 2.0;
            AddSheet(pupil, pupil.Name + " tomoe",
                new[] { -DiscGap - SheetDepth, centreY - half, centreZ - half },
                new[] { -DiscGap, centreY + half, centreZ + half },
                textureCode, TomoeTextureSize, TomoeTextureSize, DiscGlow);
        }

        /// <summary>Adds a thin box under <paramref name="parent"/> whose front (west) face shows the whole texture.</summary>
        static void AddSheet(ShapeElement parent, string name, double[] from, double[] to, string textureCode, int width, int height, int glow)
        {
            var sheet = new ShapeElement
            {
                Name = name,
                From = from,
                To = to,
                RotationOrigin = new[] { 0.0, 0.0, 0.0 },
                ParentElement = parent,
                JointId = parent.JointId,
                FacesResolved = new ShapeElementFace[6]
            };
            sheet.FacesResolved[BlockFacing.WEST.Index] = new ShapeElementFace
            {
                Texture = textureCode,
                Uv = new[] { 0f, 0f, width, height },
                Glow = glow
            };

            var children = parent.Children ?? Array.Empty<ShapeElement>();
            var grown = new ShapeElement[children.Length + 1];
            children.CopyTo(grown, 0);
            grown[children.Length] = sheet;
            parent.Children = grown;
        }
    }
}
