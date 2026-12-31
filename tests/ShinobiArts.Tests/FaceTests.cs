using System;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;
using Xunit;

namespace ShinobiArts.Tests
{
    public class FaceTests
    {
        const int PictureSize = 96;
        const double Blocks = 0.62;

        // The eyes inside a player's head, and the middle of the head, as in the game's player model.
        static readonly Vec3f Eyes = new Vec3f(1.3f / 16, 3.5f / 16, 2.5f / 16);
        static readonly float[] HeadCenter = { 2.75f / 16, 2.9f / 16, 2.5f / 16, 1 };
        static readonly float[] Forward = { -1, 0, 0, 0 };

        /// <summary>The head of a standing player, moved and turned by an animation.</summary>
        static float[] Head(float turn, float nod) => new Matrixf().Translate(8 / 16f, 25.3f / 16, 5.5f / 16).RotateY(turn).RotateZ(nod).Values;

        /// <summary>The matrix the game itself draws a creature in a window with.</summary>
        static float[] GameMatrix(FaceFraming framing, float rotateYDeg, float modelSize) => new Matrixf()
            .Translate(framing.X, framing.Y, 0)
            .Translate(framing.Size, 2 * framing.Size, 0)
            .RotateX(GameMath.PI)
            .RotateY(framing.Yaw + rotateYDeg * GameMath.DEG2RAD)
            .Scale(modelSize * framing.Size, modelSize * framing.Size, modelSize * framing.Size)
            .Translate(-0.5f, 0f, -0.5f)
            .Translate(0.5f, 0f, 0.5f).Scale(1, 1, -1).Translate(-0.5f, 0f, -0.5f)
            .Values;

        [Theory]
        [InlineData(0, 0, 0, 1)]
        [InlineData(0.8f, 0, 0, 1)]
        [InlineData(-2.5f, 0.4f, 0, 1)]
        [InlineData(3f, -0.4f, 90, 1.3f)]
        public void AHeadIsInTheMiddleAndFacesTheViewer(float turn, float nod, float rotateY, float modelSize)
        {
            float[] head = Head(turn, nod);
            FaceFraming framing = FaceFraming.OfHead(head, Eyes, rotateY, modelSize, Blocks, PictureSize);
            float[] all = Mat4f.Mul(Mat4f.Create(), GameMatrix(framing, rotateY, modelSize), head);

            float[] center = Mat4f.MulWithVec4(all, HeadCenter);
            Assert.Equal(PictureSize / 2f, center[0], 0.5f);
            Assert.Equal(PictureSize / 2f, center[1], 0.5f);

            float[] forward = Mat4f.MulWithVec4(all, Forward);
            double length = Math.Sqrt(forward[0] * forward[0] + forward[1] * forward[1] + forward[2] * forward[2]);
            Assert.True(forward[2] / length > 0.8, "faces away: " + string.Join(" ", forward));
        }

        [Fact]
        public void TheWholeHeadFits()
        {
            float[] head = Head(0.3f, -0.1f);
            FaceFraming framing = FaceFraming.OfHead(head, Eyes, 0, 1, Blocks, PictureSize);
            float[] all = Mat4f.Mul(Mat4f.Create(), GameMatrix(framing, 0, 1), head);
            foreach (float x in new[] { 0f, 5.5f })
            {
                foreach (float y in new[] { 0f, 5f })
                {
                    foreach (float z in new[] { 0f, 5f })
                    {
                        float[] corner = Mat4f.MulWithVec4(all, new[] { x / 16, y / 16, z / 16, 1 });
                        Assert.InRange(corner[0], 8, PictureSize - 8);
                        Assert.InRange(corner[1], 8, PictureSize - 8);
                    }
                }
            }
        }

        [Fact]
        public void TheTopOfTheHeadIsAtTheTopOfThePicture()
        {
            float[] head = Head(0, 0);
            float[] all = Mat4f.Mul(Mat4f.Create(), GameMatrix(FaceFraming.OfHead(head, Eyes, 0, 1, Blocks, PictureSize), 0, 1), head);
            float top = Mat4f.MulWithVec4(all, new[] { 0.1f, 5f / 16, 0.1f, 1 })[1];
            float chin = Mat4f.MulWithVec4(all, new[] { 0.1f, 0, 0.1f, 1 })[1];
            Assert.True(top < chin);
        }

        [Fact]
        public void ACreatureIsFramedAtItsEyeHeight()
        {
            FaceFraming framing = FaceFraming.OfCreature(0.9, 0, 1.5f, 1, PictureSize);
            float[] eyes = Mat4f.MulWithVec4(GameMatrix(framing, 0, 1.5f), new[] { 0.5f, 0.6f, 0.5f, 1 });
            Assert.Equal(PictureSize / 2f, eyes[0], 0.5f);
            Assert.Equal(PictureSize / 2f, eyes[1], 0.5f);
        }

        [Fact]
        public void APlayerIdBecomesASafeFileName()
        {
            string name = FacePictures.SafeName("aB/+c==");
            Assert.Matches("^[0-9A-F]{24}$", name);
            Assert.NotEqual(name, FacePictures.SafeName("ab/+c=="));
        }
    }
}
