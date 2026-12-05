using UnityEngine;

namespace alcharmnine
{
    internal static class OrbVisualBuilder
    {
        private static Texture2D _orbTexture;
        private static Sprite _orbSprite;
        private static Texture2D _beamTexture;
        private static Sprite _beamSprite;
        private static Material _fallbackSpriteMaterial;

        public static Sprite GetOrCreateOrbSprite()
        {
            if (_orbSprite != null)
            {
                return _orbSprite;
            }

            // Style B 原生 18x18 像素风蓝白空心光球（FilterMode.Point）
            int size = ModConstants.OrbPixelTextureSize;
            _orbTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            _orbTexture.filterMode = FilterMode.Point;
            _orbTexture.wrapMode = TextureWrapMode.Clamp;

            Color[] pixels = new Color[size * size];
            float center = (size - 1) * 0.5f;
            float radius = 8.4f;

            for (int y = 0; y < size; y++)
            {
                float dy = y - center;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / radius;

                    if (d <= ModConstants.OrbPixelInnerHollowRatio || d > 1.03f)
                    {
                        pixels[row + x] = Color.clear;
                    }
                    else if (d > 0.89f)
                    {
                        pixels[row + x] = ModConstants.OrbPixelOutlineColor;
                    }
                    else if (d > 0.77f)
                    {
                        pixels[row + x] = ModConstants.OrbOuterBlueColor;
                    }
                    else if (d > 0.56f)
                    {
                        pixels[row + x] = ModConstants.OrbWhiteRingColor;
                    }
                    else if (d > 0.40f)
                    {
                        pixels[row + x] = ((x + y) & 1) == 0
                            ? ModConstants.OrbGradientLightBlueColor
                            : ModConstants.OrbGradientMidWhiteColor;
                    }
                    else
                    {
                        pixels[row + x] = ModConstants.OrbGradientLightBlueColor;
                    }
                }
            }

            _orbTexture.SetPixels(pixels);
            _orbTexture.Apply(false, true);

            float ppu = size / (ModConstants.OrbWorldRadius * 2.0f);
            _orbSprite = Sprite.Create(
                _orbTexture,
                new Rect(0f, 0f, size, size),
                new Vector2(0.5f, 0.5f),
                ppu);
            _orbSprite.name = "CharmOrb_PixelBody";
            return _orbSprite;
        }

        public static Sprite GetOrCreateBeamSprite()
        {
            if (_beamSprite != null)
            {
                return _beamSprite;
            }

            // 像素风微发散（~1~2°）加宽中心光束：起点窄、向外渐宽，纯白光芯 + 淡冰蓝边缘
            int width = ModConstants.OrbBeamTextureWidth;
            int height = ModConstants.OrbBeamTextureHeight;
            _beamTexture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            _beamTexture.filterMode = FilterMode.Point;
            _beamTexture.wrapMode = TextureWrapMode.Clamp;

            Color[] pixels = new Color[width * height];
            float centerY = (height - 1) * 0.5f;

            for (int y = 0; y < height; y++)
            {
                float dy = Mathf.Abs(y - centerY);
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    float u = (float)x / Mathf.Max(1, width - 1);
                    // 从圆心空心区起渐现，向外微发散加宽（起点半宽 0.65px -> 末端半宽 1.65px）
                    if (u < 0.14f)
                    {
                        pixels[row + x] = Color.clear;
                        continue;
                    }

                    float t = (u - 0.14f) / 0.86f;
                    float halfW = Mathf.Lerp(0.65f, 1.65f, t);

                    if (dy <= halfW * 0.52f)
                    {
                        pixels[row + x] = Color.white;
                    }
                    else if (dy <= halfW)
                    {
                        pixels[row + x] = ModConstants.OrbBeamEdgeColor;
                    }
                    else
                    {
                        pixels[row + x] = Color.clear;
                    }
                }
            }

            _beamTexture.SetPixels(pixels);
            _beamTexture.Apply(false, true);

            float desiredLength = ModConstants.OrbWorldRadius * ModConstants.OrbBeamLengthRatio;
            float ppu = width / desiredLength;
            _beamSprite = Sprite.Create(
                _beamTexture,
                new Rect(0f, 0f, width, height),
                new Vector2(0f, 0.5f),
                ppu);
            _beamSprite.name = "CharmOrb_PixelFanBeam";
            return _beamSprite;
        }

        public static Material GetSpriteMaterial()
        {
            if (_fallbackSpriteMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    _fallbackSpriteMaterial = new Material(shader);
                }
            }

            if (_fallbackSpriteMaterial != null)
            {
                return _fallbackSpriteMaterial;
            }

            if (CombatManager.Instance != null && CombatManager.Instance.spriteLitMaterial != null)
            {
                return CombatManager.Instance.spriteLitMaterial;
            }

            return null;
        }

        public static void DisposeAll()
        {
            if (_orbSprite != null)
            {
                Object.Destroy(_orbSprite);
                _orbSprite = null;
            }

            if (_orbTexture != null)
            {
                Object.Destroy(_orbTexture);
                _orbTexture = null;
            }

            if (_beamSprite != null)
            {
                Object.Destroy(_beamSprite);
                _beamSprite = null;
            }

            if (_beamTexture != null)
            {
                Object.Destroy(_beamTexture);
                _beamTexture = null;
            }

            if (_fallbackSpriteMaterial != null)
            {
                Object.Destroy(_fallbackSpriteMaterial);
                _fallbackSpriteMaterial = null;
            }
        }
    }
}
