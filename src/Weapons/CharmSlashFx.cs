using System;
using UnityEngine;

namespace alcharmnine
{
    // Procedural, client-only slash effects (point-filtered blue/white pixel style).
    internal static class CharmSlashFxBuilder
    {
        private static Sprite _arcSprite;
        private static Sprite _ringSprite;
        private static Texture2D _arcTexture;
        private static Texture2D _ringTexture;

        // Constant-width arc (inner/outer radius difference is constant, no tapering tip).
        public static Sprite GetArcSprite()
        {
            if (_arcSprite == null)
            {
                _arcTexture = BuildTexture(ModConstants.SlashArcTextureSize, ModConstants.SlashArcHalfAngleDeg, ModConstants.SlashArcThicknessRatio, true);
                _arcSprite = Sprite.Create(_arcTexture, new Rect(0f, 0f, _arcTexture.width, _arcTexture.height),
                    new Vector2(0.5f, 0.5f), _arcTexture.width * 0.5f);
                _arcSprite.name = "CharmSlashArc";
            }
            return _arcSprite;
        }

        public static Sprite GetRingSprite()
        {
            if (_ringSprite == null)
            {
                _ringTexture = BuildTexture(ModConstants.DashRingTextureSize, 180f, ModConstants.DashRingThicknessRatio, false);
                _ringSprite = Sprite.Create(_ringTexture, new Rect(0f, 0f, _ringTexture.width, _ringTexture.height),
                    new Vector2(0.5f, 0.5f), _ringTexture.width * 0.5f);
                _ringSprite.name = "CharmDashRing";
            }
            return _ringSprite;
        }

        // 原生 16 PPU 像素刀光：外白 -> 浅冰蓝 -> 通透深蓝 -> 内缘透明，使用 2x2 像素抖动保留清晰像素颗粒感与平滑过渡
        private static Texture2D BuildTexture(int size, float halfAngleDeg, float thicknessRatio, bool angularFade)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color[] pixels = new Color[size * size];
            float c = (size - 1) * 0.5f;
            float outer = size * 0.5f - 0.5f;
            float inner = outer * (1f - thicknessRatio);
            float band = Mathf.Max(1f, outer - inner);

            // 2x2 Bayer 像素抖动阈值矩阵
            float[,] bayer2x2 = { { 0.25f, 0.75f }, { 0.75f, 0.25f } };

            for (int y = 0; y < size; y++)
            {
                float dy = y - c;
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    Color col = Color.clear;
                    if (r <= outer && r >= inner)
                    {
                        float signedAng = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                        float absAng = Mathf.Abs(signedAng);
                        if (absAng <= halfAngleDeg)
                        {
                            float t = Mathf.Clamp01((r - inner) / band); // 0 inner .. 1 outer
                            float dither = bayer2x2[x & 1, y & 1];

                            // 分级色带 + 像素抖动过渡：外白 -> 浅冰蓝 -> 深蓝
                            Color rgb;
                            if (t >= 0.80f)
                            {
                                float k = Mathf.InverseLerp(0.80f, 0.94f, t);
                                rgb = k > dither ? ModConstants.SlashFxOuterWhite : ModConstants.SlashFxMidIceBlue;
                            }
                            else if (t >= 0.44f)
                            {
                                float k = Mathf.InverseLerp(0.44f, 0.78f, t);
                                rgb = k > dither ? ModConstants.SlashFxMidIceBlue : ModConstants.SlashFxInnerDeepBlue;
                            }
                            else
                            {
                                rgb = ModConstants.SlashFxInnerDeepBlue;
                            }

                            // 阶梯式像素透明度（5 档），兼顾半透明不挡视线与像素感
                            float radialAlpha = t < 0.55f ? (t / 0.55f) : 1f;
                            float angAlpha = 1f;
                            if (angularFade && halfAngleDeg > 0.01f)
                            {
                                float u = Mathf.Clamp01((signedAng + halfAngleDeg) / (2f * halfAngleDeg));
                                angAlpha = u;
                            }

                            float rawAlpha = radialAlpha * angAlpha;
                            // 极淡内缘/尾端用像素抖动自然消隐
                            if (rawAlpha > 0.12f && (rawAlpha >= 0.35f || rawAlpha * 2.5f > dither))
                            {
                                float quantized = Mathf.Ceil(rawAlpha * 4f) / 4f;
                                col = new Color(rgb.r, rgb.g, rgb.b, quantized * ModConstants.SlashFxPeakAlpha);
                            }
                        }
                    }
                    pixels[y * size + x] = col;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            return tex;
        }

        public static void DisposeAll()
        {
            if (_arcSprite != null) UnityEngine.Object.Destroy(_arcSprite);
            if (_ringSprite != null) UnityEngine.Object.Destroy(_ringSprite);
            if (_arcTexture != null) UnityEngine.Object.Destroy(_arcTexture);
            if (_ringTexture != null) UnityEngine.Object.Destroy(_ringTexture);
            _arcSprite = null;
            _ringSprite = null;
            _arcTexture = null;
            _ringTexture = null;
        }

        private static SpriteRenderer FindBodyRenderer(UnitAvatar owner)
        {
            SpriteRenderer best = null;
            float bestH = -1f;
            SpriteRenderer[] srs = owner.GetComponentsInChildren<SpriteRenderer>(false);
            for (int i = 0; i < srs.Length; i++)
            {
                if (srs[i] == null || srs[i].sprite == null)
                {
                    continue;
                }
                float h = srs[i].bounds.size.y;
                if (h > bestH)
                {
                    bestH = h;
                    best = srs[i];
                }
            }
            return best;
        }

        private static CharmSlashFx Spawn(UnitAvatar owner, Sprite sprite, string name)
        {
            GameObject go = new GameObject(name);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            Material mat = OrbVisualBuilder.GetSpriteMaterial();
            SpriteRenderer body = FindBodyRenderer(owner);
            if (body != null)
            {
                sr.sortingLayerID = body.sortingLayerID;
                sr.sortingOrder = body.sortingOrder + 12;
                go.layer = body.gameObject.layer;
                if (mat == null)
                {
                    mat = body.sharedMaterial;
                }
            }
            else
            {
                sr.sortingOrder = 32;
            }
            if (mat != null)
            {
                sr.sharedMaterial = mat;
            }

            CharmSlashFx fx = go.AddComponent<CharmSlashFx>();
            fx.Renderer = sr;
            return fx;
        }

        // aimAngleDeg: aim direction in degrees; sweepSign flips forehand/backhand sweep direction.
        public static void SpawnBasicSlash(UnitAvatar owner, float centerY, float aimAngleDeg, float outerRadius, float sweepSign)
        {
            if (owner == null)
            {
                return;
            }
            CharmSlashFx fx = Spawn(owner, GetArcSprite(), "CharmSlashArcFx");
            float half = ModConstants.SlashArcSweepDeg * 0.5f;
            fx.Init(owner.transform, Vector3.up * centerY, outerRadius, outerRadius,
                aimAngleDeg - sweepSign * half, aimAngleDeg + sweepSign * half,
                ModConstants.SlashArcDuration, false, sweepSign >= 0f ? 1f : -1f);
        }

        public static void SpawnDashRing(UnitAvatar owner, Vector3 worldCenter, float outerRadius)
        {
            if (owner == null)
            {
                return;
            }
            CharmSlashFx fx = Spawn(owner, GetRingSprite(), "CharmDashRingFx");
            fx.InitFixedCenter(worldCenter, outerRadius * 0.8f, outerRadius, 0f, 120f, ModConstants.DashRingDuration, true);
        }
    }

    internal sealed class CharmSlashFx : MonoBehaviour
    {
        public SpriteRenderer Renderer;

        private Transform _follow;
        private Vector3 _followOffset;
        private Vector3 _fixedCenter;
        private bool _useFixed;
        private float _scaleFrom;
        private float _scaleTo;
        private float _angleFrom;
        private float _angleTo;
        private float _duration;
        private float _elapsed;
        private bool _fadeInOut;
        private float _flipY = 1f;

        public void Init(Transform follow, Vector3 followOffset, float scaleFrom, float scaleTo,
            float angleFrom, float angleTo, float duration, bool fadeInOut, float flipY = 1f)
        {
            _follow = follow;
            _followOffset = followOffset;
            _useFixed = false;
            _flipY = flipY;
            Setup(scaleFrom, scaleTo, angleFrom, angleTo, duration, fadeInOut);
        }

        public void InitFixedCenter(Vector3 center, float scaleFrom, float scaleTo,
            float angleFrom, float angleTo, float duration, bool fadeInOut)
        {
            _fixedCenter = center;
            _useFixed = true;
            _flipY = 1f;
            Setup(scaleFrom, scaleTo, angleFrom, angleTo, duration, fadeInOut);
        }

        private void Setup(float scaleFrom, float scaleTo, float angleFrom, float angleTo, float duration, bool fadeInOut)
        {
            _scaleFrom = scaleFrom;
            _scaleTo = scaleTo;
            _angleFrom = angleFrom;
            _angleTo = angleTo;
            _duration = Mathf.Max(0.05f, duration);
            _fadeInOut = fadeInOut;
            Apply(0f);
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);
            Apply(t);
            if (t >= 1f)
            {
                Destroy(gameObject);
            }
        }

        private void Apply(float t)
        {
            float eased = 1f - (1f - t) * (1f - t);
            float scale = Mathf.Lerp(_scaleFrom, _scaleTo, eased);
            transform.localScale = new Vector3(scale, scale * _flipY, 1f);
            transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(_angleFrom, _angleTo, eased));

            Vector3 pos = _useFixed
                ? _fixedCenter
                : (_follow != null ? _follow.position + _followOffset : transform.position);
            transform.position = pos;

            if (Renderer != null)
            {
                float a = _fadeInOut ? Mathf.Sin(t * Mathf.PI) : (1f - t * t);
                Color c = Renderer.color;
                c.a = Mathf.Clamp01(a);
                Renderer.color = c;
            }
        }
    }
}
