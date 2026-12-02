using System;
using System.Threading.Tasks;
using UnityEngine;

namespace DuskPatrol
{
    public sealed class WorldData
    {
        public const int Size = 2048;
        public const int Cell = 5;
        public const float WorldLength = Size * Cell;
        public const float CloudWorldLength = WorldLength * 0.5f;
        public const float HeightMin = -96.0f;
        public const float HeightSpan = 512.0f;
        public const int CloudSize = 512;
        public const float Axis1X = 0.7474f;
        public const float Axis1Z = 0.6644f;
        public const float Axis2X = -0.6644f;
        public const float Axis2Z = 0.7474f;

        private static readonly float[] GradientX = new float[16];
        private static readonly float[] GradientY = new float[16];

        public readonly float[] Height = new float[Size * Size];
        public readonly byte[] TerrainPixels = new byte[Size * Size * 4];
        public readonly byte[] CloudPixels = new byte[CloudSize * CloudSize];

        static WorldData()
        {
            for (int i = 0; i < 16; i++)
            {
                GradientX[i] = Mathf.Cos(i / 16.0f * Mathf.PI * 2.0f);
                GradientY[i] = Mathf.Sin(i / 16.0f * Mathf.PI * 2.0f);
            }
        }

        public static WorldData Generate()
        {
            var data = new WorldData();
            byte[] biome = new byte[Size * Size];
            Parallel.For(0, Size, new ParallelOptions { MaxDegreeOfParallelism = 8 }, y =>
            {
                float v = (float)y / Size;
                int row = y * Size;
                for (int x = 0; x < Size; x++)
                {
                    float u = (float)x / Size;
                    data.Height[row + x] = HeightAtUv(u, v);
                    float q = Fbm(u, v, 28, 3, 0.55f, 7007u) * 0.5f + 0.5f;
                    biome[row + x] = (byte)Mathf.Clamp(Mathf.RoundToInt(q * 255.0f), 0, 255);
                }
            });

            const float drop = 0.50952545f * Cell;
            const float softness = 7.0f;
            for (int y = 0; y < Size; y++)
            {
                int row = y * Size;
                float shadow = -1.0e9f;
                for (int k = 0; k < Size * 2; k++)
                {
                    int x = k >= Size ? k - Size : k;
                    float surface = Mathf.Max(data.Height[row + x], 0.0f);
                    shadow = Mathf.Max(shadow - drop, surface);
                    if (k >= Size)
                    {
                        float value = Mathf.Min(1.0f, (shadow - surface) / softness);
                        data.TerrainPixels[(row + x) * 4 + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(value * 255.0f), 0, 255);
                    }
                }
            }

            for (int i = 0; i < Size * Size; i++)
            {
                float q = Mathf.Clamp01((data.Height[i] - HeightMin) / HeightSpan);
                uint packed = (uint)Mathf.RoundToInt(q * 65535.0f);
                data.TerrainPixels[i * 4] = (byte)((packed >> 8) & 0xff);
                data.TerrainPixels[i * 4 + 1] = (byte)(packed & 0xff);
                data.TerrainPixels[i * 4 + 3] = biome[i];
            }

            Parallel.For(0, CloudSize, new ParallelOptions { MaxDegreeOfParallelism = 8 }, y =>
            {
                float v = (float)y / CloudSize;
                for (int x = 0; x < CloudSize; x++)
                {
                    float u = (float)x / CloudSize;
                    float warpX = Fbm(u, v, 5, 3, 0.5f, 21u);
                    float warpY = Fbm(u, v, 5, 3, 0.5f, 22u);
                    float warpedU = u + 0.012f * warpX;
                    float warpedV = v + 0.012f * warpY;
                    float coverage = SmoothStep(0.40f, 0.66f, Fbm(u, v, 3, 4, 0.5f, 4242u) * 0.5f + 0.5f);
                    float big = Worley(warpedU, warpedV, 38, 77u);
                    float medium = Worley(warpedU + 0.013f, warpedV + 0.031f, 64, 78u);
                    float small = Worley(warpedU + 0.4f, warpedV + 0.7f, 112, 79u);
                    float lone = SmoothStep(0.55f, 0.9f, Worley(u, v, 11, 80u));
                    float cloud = (0.16f + 0.84f * Mathf.Max(coverage, lone * 0.8f)) *
                                  (0.62f * big + 0.26f * medium + 0.16f * small);
                    data.CloudPixels[y * CloudSize + x] = (byte)Mathf.Clamp(Mathf.RoundToInt(cloud * 255.0f), 0, 255);
                }
            });
            return data;
        }

        public float SampleHeight(float x, float z)
        {
            float u = (x * Axis1X + z * Axis1Z) / WorldLength * Size - 0.5f;
            float v = (x * Axis2X + z * Axis2Z) / WorldLength * Size - 0.5f;
            int x0 = Mathf.FloorToInt(u);
            int y0 = Mathf.FloorToInt(v);
            float fx = u - x0;
            float fy = v - y0;
            int xa = Mod(x0, Size);
            int ya = Mod(y0, Size);
            int xb = xa + 1 == Size ? 0 : xa + 1;
            int yb = ya + 1 == Size ? 0 : ya + 1;
            float a = Height[ya * Size + xa];
            float b = Height[ya * Size + xb];
            float c = Height[yb * Size + xa];
            float d = Height[yb * Size + xb];
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }

        public Texture2D CreateTerrainTexture()
        {
            var pixels = new Color32[Size * Size];
            for (int i = 0; i < pixels.Length; i++)
            {
                int offset = i * 4;
                pixels[i] = new Color32(TerrainPixels[offset], TerrainPixels[offset + 1], TerrainPixels[offset + 2], TerrainPixels[offset + 3]);
            }
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            return texture;
        }

        public Texture2D CreateCloudTexture()
        {
            var pixels = new Color32[CloudSize * CloudSize];
            for (int i = 0; i < pixels.Length; i++)
            {
                byte value = CloudPixels[i];
                pixels[i] = new Color32(value, value, value, 255);
            }
            var texture = new Texture2D(CloudSize, CloudSize, TextureFormat.RGBA32, true, true)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            return texture;
        }

        private static float HeightAtUv(float u, float v)
        {
            float warpX = Fbm(u, v, 3, 3, 0.5f, 11u);
            float warpY = Fbm(u, v, 3, 3, 0.5f, 47u);
            float warpedU = u + 0.045f * warpX;
            float warpedV = v + 0.045f * warpY;
            float continents = Fbm(warpedU, warpedV, 6, 8, 0.52f, 901u);
            float mountains = SmoothStep(-0.30f, 0.16f, Fbm(warpedU + 0.37f, warpedV + 0.11f, 3, 3, 0.5f, 333u));
            float ridges = Ridged(warpedU, warpedV, 12, 5, 5150u);
            float height = (continents + 0.035f) * 185.0f;
            if (height > 0.0f)
            {
                float inland = SmoothStep(4.0f, 55.0f, height);
                height += inland * mountains * (ridges * ridges * 225.0f + ridges * 48.0f);
                height += inland * (1.0f - mountains) * ridges * 32.0f;
                if (height < 9.0f)
                    height = 9.0f * Mathf.Pow(height / 9.0f, 1.7f);
            }
            else
            {
                height *= 0.9f;
            }
            return height;
        }

        private static float Fbm(float u, float v, int period, int octaves, float gain, uint seed)
        {
            float amplitude = 1.0f;
            float sum = 0.0f;
            float normalization = 0.0f;
            for (int octave = 0; octave < octaves; octave++)
            {
                sum += amplitude * PeriodicNoise(u * period, v * period, period, seed + (uint)octave * 131u);
                normalization += amplitude;
                amplitude *= gain;
                period *= 2;
            }
            return sum / normalization;
        }

        private static float Ridged(float u, float v, int period, int octaves, uint seed)
        {
            float amplitude = 1.0f;
            float sum = 0.0f;
            float normalization = 0.0f;
            float weight = 1.0f;
            for (int octave = 0; octave < octaves; octave++)
            {
                float noise = 1.0f - Mathf.Abs(PeriodicNoise(u * period, v * period, period, seed + (uint)octave * 71u));
                noise *= noise;
                noise *= weight;
                weight = Mathf.Clamp01(noise * 1.6f);
                sum += amplitude * noise;
                normalization += amplitude;
                amplitude *= 0.5f;
                period *= 2;
            }
            return sum / normalization;
        }

        private static float PeriodicNoise(float x, float y, int period, uint seed)
        {
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float fx = x - x0;
            float fy = y - y0;
            int xa = Mod(x0, period);
            int ya = Mod(y0, period);
            int xb = xa + 1 == period ? 0 : xa + 1;
            int yb = ya + 1 == period ? 0 : ya + 1;
            float u = fx * fx * fx * (fx * (fx * 6.0f - 15.0f) + 10.0f);
            float v = fy * fy * fy * (fy * (fy * 6.0f - 15.0f) + 10.0f);
            int g00 = (int)(Hash2(xa, ya, seed) & 15u);
            int g10 = (int)(Hash2(xb, ya, seed) & 15u);
            int g01 = (int)(Hash2(xa, yb, seed) & 15u);
            int g11 = (int)(Hash2(xb, yb, seed) & 15u);
            float n00 = GradientX[g00] * fx + GradientY[g00] * fy;
            float n10 = GradientX[g10] * (fx - 1.0f) + GradientY[g10] * fy;
            float n01 = GradientX[g01] * fx + GradientY[g01] * (fy - 1.0f);
            float n11 = GradientX[g11] * (fx - 1.0f) + GradientY[g11] * (fy - 1.0f);
            float a = n00 + (n10 - n00) * u;
            float b = n01 + (n11 - n01) * u;
            return (a + (b - a) * v) * 1.5f;
        }

        private static float Worley(float u, float v, int period, uint seed)
        {
            float x = u * period;
            float y = v * period;
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float best = 9.0f;
            for (int j = -1; j <= 1; j++)
            {
                for (int i = -1; i <= 1; i++)
                {
                    int cellX = x0 + i;
                    int cellY = y0 + j;
                    uint hash = Hash2(Mod(cellX, period), Mod(cellY, period), seed);
                    float pointX = cellX + (hash & 1023u) / 1023.0f;
                    float pointY = cellY + ((hash >> 10) & 1023u) / 1023.0f;
                    float distance = (pointX - x) * (pointX - x) + (pointY - y) * (pointY - y);
                    if (distance < best)
                        best = distance;
                }
            }
            return Mathf.Max(0.0f, 1.0f - Mathf.Sqrt(best));
        }

        private static uint Hash2(int x, int y, uint seed)
        {
            unchecked
            {
                uint hash = (uint)x * 0x27d4eb2du ^ (uint)y * 0x165667b1u ^ seed;
                hash = (hash ^ (hash >> 15)) * 0x85ebca6bu;
                hash = (hash ^ (hash >> 13)) * 0xc2b2ae35u;
                return hash ^ (hash >> 16);
            }
        }

        private static int Mod(int value, int period)
        {
            int result = value % period;
            return result < 0 ? result + period : result;
        }

        private static float SmoothStep(float a, float b, float value)
        {
            float t = Mathf.Clamp01((value - a) / (b - a));
            return t * t * (3.0f - 2.0f * t);
        }
    }
}
