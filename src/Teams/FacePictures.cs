using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>
    /// Client: small pictures of how each teammate looked when this player last saw them, disguise included. A picture is
    /// drawn off screen with the game's own creature renderer, and kept as a PNG per world so it is still there after a restart.
    /// Call it while the game draws its windows; the creature renderer needs their shader.
    /// </summary>
    public sealed class FacePictures : IDisposable
    {
        sealed class Picture
        {
            public LoadedTexture Texture;
            /// <summary>A picture that is not on disk yet, or null.</summary>
            public BitmapRef Unsaved;
            /// <summary>Reads the picture of an earlier visit from disk.</summary>
            public BackgroundJob<BitmapExternal> Loading;
            public long NextLookMs;
            public long NextSaveMs;
        }

        /// <summary>Teammates further away than this are too far to make out.</summary>
        const double SightRange = 8;

        /// <summary>Edge of a picture in pixels.</summary>
        const int PictureSize = 96;

        /// <summary>Blocks across a player's picture: the head and room for a hat.</summary>
        const double HeadBlocks = 0.62;

        const int RetakeMs = 5000, LookAgainMs = 500, SaveMs = 60000;

        /// <summary>Depth at which the game draws its own item pictures.</summary>
        const double Depth = 500;

        static readonly float[] Backdrop = { 0.16f, 0.14f, 0.12f, 1f };

        readonly ICoreClientAPI capi;
        readonly Dictionary<string, Picture> pictures = new Dictionary<string, Picture>();
        FrameBufferRef target;
        /// <summary>Writes picture files one after the other on a background thread.</summary>
        Task saving = Task.CompletedTask;

        public FacePictures(ICoreClientAPI capi)
        {
            this.capi = capi;
        }

        /// <summary>Why no pictures are taken, or null while all is well. A failed picture is never tried again in this world.</summary>
        public string Problem { get; private set; }

        /// <summary>The texture of a player's picture, or 0 while this player has never seen them.</summary>
        public int TextureOf(string uid) => Of(uid).Texture?.TextureId ?? 0;

        /// <summary>Takes at most one new picture, of a teammate who is in sight and whose picture is getting old.</summary>
        public void Update(IEnumerable<string> uids)
        {
            if (Problem != null) return;
            long now = capi.ElapsedMilliseconds;
            foreach (string uid in uids)
            {
                Picture picture = Of(uid);
                if (now < picture.NextLookMs) continue;
                picture.NextLookMs = now + LookAgainMs;
                EntityPlayer teammate = capi.World.PlayerByUid(uid)?.Entity;
                if (teammate == null || !teammate.Alive || !InSight(teammate)) continue;
                if (!Take(uid, teammate)) continue;
                picture.NextLookMs = now + RetakeMs;
                if (now >= picture.NextSaveMs)
                {
                    picture.NextSaveMs = now + SaveMs;
                    Save(uid, picture);
                }
                return;
            }
        }

        /// <summary>Takes a picture of how a creature or player looks now. False when that cannot be drawn.</summary>
        public bool Take(string uid, Entity entity)
        {
            Entity shown = Appearance(entity);
            if (shown == null || Problem != null) return false;
            try
            {
                BitmapRef bitmap = Draw(shown);
                Picture picture = Of(uid);
                picture.Loading.Cancel();
                Show(picture, bitmap);
                picture.Unsaved?.Dispose();
                picture.Unsaved = bitmap;
                return true;
            }
            catch (Exception e)
            {
                Problem = e.Message;
                capi.Logger.Error("[shinobiarts] Team face pictures failed and are switched off: {0}", e);
                return false;
            }
        }

        /// <summary>Takes out a picture that is not worth keeping, such as a test.</summary>
        public void Drop(string uid)
        {
            if (!pictures.Remove(uid, out Picture picture)) return;
            picture.Texture?.Dispose();
            picture.Unsaved?.Dispose();
            picture.Loading.Cancel();
        }

        // ================= What is seen =================

        /// <summary>What others see: the disguise of a disguised player (null until it has arrived), or the creature itself.</summary>
        Entity Appearance(Entity entity) => HengeSystem.IsDisguised(entity) ? HengeForms.FindPuppet(capi, entity.EntityId) : entity;

        /// <summary>Within range, on the screen, and not behind a solid block.</summary>
        bool InSight(EntityPlayer teammate)
        {
            EntityPlayer self = capi.World.Player.Entity;
            if (self.Pos.Dimension != teammate.Pos.Dimension || self.Pos.DistanceTo(teammate.Pos.XYZ) > SightRange) return false;

            Vec3d head = teammate.Pos.XYZ.Add(0, teammate.LocalEyePos.Y, 0);
            IRenderAPI render = capi.Render;
            Vec3d onScreen = MatrixToolsd.Project(head, render.PerspectiveProjectionMat, render.PerspectiveViewMat, render.FrameWidth, render.FrameHeight);
            if (onScreen.Z < 0 || onScreen.X < 0 || onScreen.Y < 0 || onScreen.X > render.FrameWidth || onScreen.Y > render.FrameHeight) return false;

            Vec3d eyes = self.Pos.XYZ.Add(self.LocalEyePos.X, self.LocalEyePos.Y, self.LocalEyePos.Z);
            Vec3d way = head.SubCopy(eyes);
            int steps = Math.Max(1, (int)(way.Length() * 4));
            var pos = new BlockPos(self.Pos.Dimension);
            for (int i = 1; i < steps; i++)
            {
                double share = i / (double)steps;
                pos.Set((int)Math.Floor(eyes.X + way.X * share), (int)Math.Floor(eyes.Y + way.Y * share), (int)Math.Floor(eyes.Z + way.Z * share));
                Block block = capi.World.BlockAccessor.GetBlock(pos);
                if (block.SideOpaque.Any && block.CollisionBoxes?.Length > 0) return false;
            }
            return true;
        }

        // ================= Drawing =================

        BitmapRef Draw(Entity shown)
        {
            IRenderAPI render = capi.Render;
            target ??= CreateTarget();
            FrameBufferRef before = render.CurrentFrameBuffer;
            try
            {
                render.CurrentFrameBuffer = target;
                render.GlScissorFlag(false);
                render.GLDepthMask(true);
                render.GLEnableDepthTest();
                render.GlDisableCullFace();
                render.GlToggleBlend(true);
                render.ClearFrameBuffer(target, Backdrop);
                // Upside down, so that the first row of pixels is the top one, as in a picture file.
                render.OrthoMode(PictureSize, PictureSize, true);
                try { DrawModel(shown); }
                finally { render.PerspectiveMode(); }
                return render.GrabScreenshot(PictureSize, PictureSize, false, false);
            }
            finally
            {
                render.CurrentFrameBuffer = before;
                if (before == null) render.GlViewport(0, 0, render.FrameWidth, render.FrameHeight);
            }
        }

        void DrawModel(Entity shown)
        {
            string blockCode = shown.WatchedAttributes.GetString(BlockDisguiseRenderer.BlockCodeAttr);
            Block block = blockCode == null ? null : capi.World.GetBlock(new AssetLocation(blockCode));
            if (block != null)
            {
                capi.Render.RenderItemstackToGui(new DummySlot(new ItemStack(block)), PictureSize / 2.0, PictureSize / 2.0, Depth, PictureSize / 2f, ColorUtil.WhiteArgb, true, false, false);
                return;
            }

            FaceFraming framing = Frame(shown);
            capi.Render.RenderEntityToGui(0, shown, framing.X, framing.Y, Depth, framing.Yaw, framing.Size, ColorUtil.WhiteArgb);
        }

        static FaceFraming Frame(Entity shown)
        {
            EntityClientProperties look = shown.Properties.Client;
            double rotateY = look.Shape?.rotateY ?? 0;
            IAnimator animator = shown is EntityPlayer player ? player.TpAnimManager?.Animator : null;
            AttachmentPointAndPose eyes = animator?.GetAttachmentPointPose("Eyes");
            if (eyes != null)
            {
                AttachmentPoint point = eyes.AttachPoint;
                var inHead = new Vec3f((float)point.PosX / 16, (float)point.PosY / 16, (float)point.PosZ / 16);
                return FaceFraming.OfHead(eyes.AnimModelMatrix, inHead, rotateY, look.Size, HeadBlocks, PictureSize);
            }

            Cuboidf box = shown.SelectionBox;
            double blocks = GameMath.Clamp(0.8 * Math.Max(box.XSize, box.YSize), 0.4, 2);
            return FaceFraming.OfCreature(shown.Properties.EyeHeight, rotateY, look.Size, blocks, PictureSize);
        }

        FrameBufferRef CreateTarget()
        {
            var color = new RawTexture { Width = PictureSize, Height = PictureSize };
            var depth = new RawTexture
            {
                Width = PictureSize,
                Height = PictureSize,
                PixelFormat = EnumTexturePixelFormat.DepthComponent,
                PixelInternalFormat = EnumTextureInternalFormat.DepthComponent32
            };
            return capi.Render.CreateFrameBuffer(new FramebufferAttrs("shinobiarts-face", PictureSize, PictureSize)
            {
                Attachments = new[]
                {
                    new FramebufferAttrsAttachment { AttachmentType = EnumFramebufferAttachment.ColorAttachment0, Texture = color },
                    new FramebufferAttrsAttachment { AttachmentType = EnumFramebufferAttachment.DepthAttachment, Texture = depth }
                }
            });
        }

        void Show(Picture picture, BitmapRef bitmap)
        {
            picture.Texture ??= new LoadedTexture(capi);
            capi.Render.LoadTexture(bitmap, ref picture.Texture, true);
        }

        // ================= Files =================

        /// <summary>The picture of a player. The first time it is asked for, it is read from disk and shows a moment later.</summary>
        Picture Of(string uid)
        {
            if (pictures.TryGetValue(uid, out Picture picture)) return picture;
            pictures[uid] = picture = new Picture { Loading = new BackgroundJob<BitmapExternal>(capi, "shinobiarts-faces") };
            picture.Loading.Start(_ => Read(uid), bitmap =>
            {
                if (bitmap == null) return;
                using (bitmap) Show(picture, bitmap);
            });
            return picture;
        }

        BitmapExternal Read(string uid)
        {
            try
            {
                string file = FileOf(uid);
                return File.Exists(file) ? capi.Render.BitmapCreateFromPng(File.ReadAllBytes(file)) : null;
            }
            catch (Exception e)
            {
                capi.Logger.Warning("[shinobiarts] Could not read a team face picture: {0}", e.Message);
                return null;
            }
        }

        void Save(string uid, Picture picture)
        {
            BitmapRef bitmap = picture.Unsaved;
            picture.Unsaved = null;
            saving = saving.ContinueWith(_ => Write(uid, bitmap), TaskScheduler.Default);
        }

        void Write(string uid, BitmapRef bitmap)
        {
            try
            {
                string file = FileOf(uid);
                // The game writes over the start of an existing file, which would leave the end of a longer one behind.
                File.Delete(file);
                bitmap.Save(file);
            }
            catch (Exception e)
            {
                capi.Logger.Warning("[shinobiarts] Could not save a team face picture: {0}", e.Message);
            }
            finally
            {
                bitmap.Dispose();
            }
        }

        string FileOf(string uid)
            => Path.Combine(capi.GetOrCreateDataPath(Path.Combine("ModData", "shinobiarts", "teamfaces", SafeName(capi.World.SavegameIdentifier))), SafeName(uid) + ".png");

        /// <summary>A file name for any text; player ids contain characters that paths do not allow.</summary>
        internal static string SafeName(string anyText) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(anyText ?? "")))[..24];

        /// <summary>Writes the pictures taken since the last save, and waits until every file is complete.</summary>
        public void SaveAll()
        {
            foreach (var (uid, picture) in pictures.Where(p => p.Value.Unsaved != null)) Save(uid, picture);
            saving.Wait();
        }

        public void Dispose()
        {
            foreach (string uid in pictures.Keys.ToList()) Drop(uid);
            if (target == null) return;
            foreach (int texture in target.ColorTextureIds) capi.Render.GLDeleteTexture(texture);
            capi.Render.GLDeleteTexture(target.DepthTextureId);
            capi.Render.DestroyFrameBuffer(target);
            target = null;
        }
    }
}
