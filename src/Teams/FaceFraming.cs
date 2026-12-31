using System;
using Vintagestory.API.MathTools;

namespace ShinobiArts
{
    /// <summary>Where to draw a creature so that its head fills a small square picture. The values go to the game's RenderEntityToGui.</summary>
    public readonly record struct FaceFraming(double X, double Y, float Yaw, float Size)
    {
        /// <summary>The turn at which the game shows a model's front, which faces west in its shape file.</summary>
        const float FrontYaw = -GameMath.PIHALF;

        /// <summary>Turns the head a little to one side, as the character window does.</summary>
        const float SideTurn = 0.3f;

        /// <summary>From the eyes to the middle of the head in a player's model, in blocks.</summary>
        static readonly Vec4f EyesToHeadCenter = new Vec4f(1.45f / 16, -0.6f / 16, 0, 0);

        /// <summary>
        /// Frames a player's head wherever the current animation has put it, and turns it to the viewer.
        /// </summary>
        /// <param name="headMatrix">The animated matrix of the head, in the model's space.</param>
        /// <param name="eyes">The eyes inside the head, in blocks.</param>
        /// <param name="blocks">How many blocks the picture shows from edge to edge.</param>
        public static FaceFraming OfHead(float[] headMatrix, Vec3f eyes, double modelRotateYDeg, float modelSize, double blocks, int pictureSize)
        {
            Vec4f center = Transform(headMatrix, eyes.X + EyesToHeadCenter.X, eyes.Y + EyesToHeadCenter.Y, eyes.Z + EyesToHeadCenter.Z, 1);
            Vec4f forward = Transform(headMatrix, -1, 0, 0, 0);
            // A head that looks straight up or down (someone lying on their back) has no side to turn to.
            bool upright = forward.X * forward.X + forward.Z * forward.Z > 0.05f;
            float yaw = upright ? MathF.Atan2(forward.X, forward.Z) : FrontYaw;
            return Around(center.X, center.Y, center.Z, yaw, modelRotateYDeg, modelSize, blocks, pictureSize);
        }

        /// <summary>Frames the front of a creature whose model has no marked head, at the height of its eyes.</summary>
        public static FaceFraming OfCreature(double eyeHeight, double modelRotateYDeg, float modelSize, double blocks, int pictureSize)
            => Around(0.5, eyeHeight / modelSize, 0.5, FrontYaw, modelRotateYDeg, modelSize, blocks, pictureSize);

        /// <summary>Puts a point of the model in the middle of the picture. This undoes the moves the game makes in its own gui matrix.</summary>
        static FaceFraming Around(double x, double y, double z, float yaw, double modelRotateYDeg, float modelSize, double blocks, int pictureSize)
        {
            float turn = yaw + SideTurn;
            float size = (float)(pictureSize / (blocks * modelSize));
            double scale = size * modelSize;
            // The game mirrors the model front to back, then turns it around its middle.
            double sideways = Math.Cos(turn) * (x - 0.5) + Math.Sin(turn) * (0.5 - z);
            double middle = pictureSize / 2.0;
            return new FaceFraming(middle - size - sideways * scale, middle - 2 * size + y * scale, turn - (float)modelRotateYDeg * GameMath.DEG2RAD, size);
        }

        static Vec4f Transform(float[] matrix, float x, float y, float z, float w)
        {
            float[] moved = Mat4f.MulWithVec4(matrix, new[] { x, y, z, w });
            return new Vec4f(moved[0], moved[1], moved[2], moved[3]);
        }
    }
}
