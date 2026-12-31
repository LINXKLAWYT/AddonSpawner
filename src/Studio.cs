using System;

namespace SpawnerMod
{
    internal static class Studio
    {
        /// <summary>How far the camera has to be for the whole vehicle to fit in a 16:9 photo.</summary>
        /// <param name="fov">Vertical angle of the camera, in degrees.</param>
        public static float Distance(float width, float length, float height, float fov)
        {
            double turn = 38 * Math.PI / 180, vertical = Math.Tan(fov * Math.PI / 360);
            double across = width * Math.Cos(turn) + length * Math.Sin(turn), depth = length * Math.Cos(turn) + width * Math.Sin(turn);
            // Half of the depth, because the nose is nearer than the centre, and a margin for the height of the camera and the perspective.
            return (float)(depth / 2 + 1.3 * Math.Max(across / 2 / (vertical * 16 / 9), height / 2 / vertical));
        }
    }
}
