using System;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Client-only behaviour that draws the Sharingan's tomoe. On the seraph face each iris is a single
    /// skin pixel, too small to hold a pattern, so a thin disc with its own 16x16 texture is added in
    /// front of each pupil while the model is built. The disc is a child of the pupil, so it follows
    /// the eyes when they look around, and the eyelids sit in front of it, so blinking still covers it.
    ///
    /// <see cref="DoujutsuEyes"/> adds this behaviour to a player while their Sharingan is on, sets
    /// <see cref="Tomoe"/> from their mastery, and asks the game to rebuild the model when it changes.
    /// Faces without the vanilla pupil elements simply get no discs and keep the skin recolour.
    /// </summary>
    public class EntityBehaviorTomoeEyes : EntityBehavior
    {
        public const string Code = "shinobiarts-tomoeeyes";

        /// <summary>Texture code the discs use on the model; one per tomoe count.</summary>
        const string TextureCodePrefix = "shinobiarts-sharingan-tomoe";

        /// <summary>Texture asset for each tomoe count (1 to 3), under textures/doujutsu/.</summary>
        const string TexturePathPrefix = "shinobiarts:doujutsu/sharingan-tomoe-";

        /// <summary>Pixel size of the tomoe textures (square).</summary>
        const int TextureSize = 16;

        /// <summary>Glow level of the disc (0-255), so the eye reads in dim light.</summary>
        const int DiscGlow = 96;

        /// <summary>Most tomoe a Sharingan shows.</summary>
        public const int MaxTomoe = 3;

        /// <summary>Width and height of a disc in model units; the visible eye between the lids is about 0.66 tall.</summary>
        const double DiscSize = 0.64;

        /// <summary>How far in front of the pupil's front face the disc sits, in model units.</summary>
        const double DiscGap = 0.01;

        /// <summary>Disc thickness in model units; only its front face is drawn.</summary>
        const double DiscDepth = 0.01;

        /// <summary>
        /// Vanilla seraph face pupil elements (shapes/entity/humanoid/seraphskinparts/face/*.json). On 1.23 the game
        /// prefixes skin part element names with "skinpart-" when it adds them to the model; 1.22 keeps them as written.
        /// </summary>
        static readonly string[] PupilElements = { "R pupil", "L pupil" };

        /// <summary>How many tomoe to draw; 0 draws nothing.</summary>
        public int Tomoe;

        public EntityBehaviorTomoeEyes(Entity entity) : base(entity) { }

        public override string PropertyName() => Code;

        /// <summary>Tomoe shown for a Sharingan mastery tier: 1 at Beginner and Novice, 2 at Apprentice and Adept, 3 at Expert and Master.</summary>
        public static int TomoeForTier(int tier) => Math.Clamp(1 + (tier / 2), 1, MaxTomoe);

        public override void OnTesselation(ref Shape entityShape, string shapePathForLogging, ref bool shapeIsCloned, ref string[] willDeleteElements)
        {
            if (Tomoe <= 0 || entityShape == null || entity.Api is not ICoreClientAPI capi) return;

            string textureCode = TextureCodePrefix + Tomoe;
            if (!RegisterTexture(capi, textureCode, new AssetLocation(TexturePathPrefix + Tomoe))) return;

            if (!shapeIsCloned)
            {
                entityShape = entityShape.Clone();
                shapeIsCloned = true;
            }
            entityShape.TextureSizes[textureCode] = new[] { TextureSize, TextureSize };
            foreach (string name in PupilElements)
            {
                ShapeElement pupil = FindElement(entityShape.Elements, name);
                if (pupil != null) AddDisc(pupil, textureCode);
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

        /// <summary>Puts the tomoe texture into the entity atlas and the entity's texture list, as vanilla does for skin parts.</summary>
        bool RegisterTexture(ICoreClientAPI capi, string textureCode, AssetLocation path)
        {
            var textures = entity.Properties.Client.Textures;
            if (textures.TryGetValue(textureCode, out var known) && known.Baked != null) return true;
            var texture = new CompositeTexture(path);
            texture.Bake(capi.Assets);
            if (!capi.EntityTextureAtlas.GetOrInsertTexture(texture.Baked.TextureFilenames[0], out int subId, out _))
            {
                capi.Logger.Warning("[shinobiarts] Sharingan tomoe texture {0} not found.", path);
                return false;
            }
            texture.Baked.TextureSubId = subId;
            textures[textureCode] = texture;
            return true;
        }

        /// <summary>Adds a square disc centred on the pupil, just in front of it (the face looks toward -X).</summary>
        static void AddDisc(ShapeElement pupil, string textureCode)
        {
            if (pupil.From == null || pupil.To == null) return;
            double centreY = (pupil.To[1] - pupil.From[1]) / 2.0;
            double centreZ = (pupil.To[2] - pupil.From[2]) / 2.0;
            double half = DiscSize / 2.0;
            var disc = new ShapeElement
            {
                Name = pupil.Name + " tomoe",
                From = new[] { -DiscGap - DiscDepth, centreY - half, centreZ - half },
                To = new[] { -DiscGap, centreY + half, centreZ + half },
                RotationOrigin = new[] { 0.0, 0.0, 0.0 },
                ParentElement = pupil,
                JointId = pupil.JointId,
                FacesResolved = new ShapeElementFace[6]
            };
            disc.FacesResolved[BlockFacing.WEST.Index] = new ShapeElementFace
            {
                Texture = textureCode,
                Uv = new[] { 0f, 0f, TextureSize, TextureSize },
                Glow = DiscGlow
            };

            var children = pupil.Children ?? Array.Empty<ShapeElement>();
            var grown = new ShapeElement[children.Length + 1];
            children.CopyTo(grown, 0);
            grown[children.Length] = disc;
            pupil.Children = grown;
        }
    }
}
