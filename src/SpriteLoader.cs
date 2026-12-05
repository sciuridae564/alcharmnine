using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace alcharmnine
{
    internal static class SpriteLoader
    {
        private static readonly Dictionary<string, Texture2D> CachedTextures = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Sprite> CachedSprites = new Dictionary<string, Sprite>();
        private static readonly List<Texture2D> OwnedTextures = new List<Texture2D>();

        public static Sprite LoadPixelSprite(
            WorkshopModContext context,
            string relativePath,
            float pixelsPerUnit,
            Vector2 pivot)
        {
            if (context == null || string.IsNullOrEmpty(relativePath))
            {
                Debug.LogWarning($"{ModConstants.LogPrefix} 无法加载图标：上下文或路径为空。");
                return null;
            }

            string cacheKey = $"{relativePath}|{pixelsPerUnit:F2}|{pivot.x:F2},{pivot.y:F2}";
            if (CachedSprites.TryGetValue(cacheKey, out Sprite cached) && cached != null)
            {
                return cached;
            }

            Texture2D texture = GetOrLoadTexture(context, relativePath);
            if (texture == null)
            {
                return null;
            }

            float validPpu = pixelsPerUnit > 0.01f ? pixelsPerUnit : ModConstants.NativePixelPpu;
            Rect fullRect = new Rect(0f, 0f, texture.width, texture.height);
            Sprite sprite = Sprite.Create(texture, fullRect, pivot, validPpu);
            sprite.name = Path.GetFileNameWithoutExtension(relativePath);
            CachedSprites[cacheKey] = sprite;

            Debug.Log(
                $"{ModConstants.LogPrefix} 已加载预裁剪像素图 '{relativePath}': {texture.width}x{texture.height}, ppu={validPpu:F1}, pivot=({pivot.x:F2},{pivot.y:F2})");
            return sprite;
        }

        private static Texture2D GetOrLoadTexture(WorkshopModContext context, string relativePath)
        {
            if (CachedTextures.TryGetValue(relativePath, out Texture2D existing) && existing != null)
            {
                return existing;
            }

            string fullPath;
            try
            {
                fullPath = context.ResolvePath(relativePath);
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 解析素材路径失败 '{relativePath}': {ex}");
                return null;
            }

            if (!File.Exists(fullPath))
            {
                Debug.LogError($"{ModConstants.LogPrefix} 找不到图标文件: {fullPath}");
                return null;
            }

            try
            {
                byte[] bytes = File.ReadAllBytes(fullPath);
                Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(texture, bytes, markNonReadable: true))
                {
                    UnityEngine.Object.Destroy(texture);
                    Debug.LogError($"{ModConstants.LogPrefix} PNG 解码失败: {fullPath}");
                    return null;
                }

                texture.filterMode = FilterMode.Point;
                texture.wrapMode = TextureWrapMode.Clamp;

                OwnedTextures.Add(texture);
                CachedTextures[relativePath] = texture;
                return texture;
            }
            catch (Exception ex)
            {
                Debug.LogError($"{ModConstants.LogPrefix} 加载图标异常 '{fullPath}': {ex}");
                return null;
            }
        }

        public static void DisposeAll()
        {
            foreach (Sprite sprite in CachedSprites.Values)
            {
                if (sprite != null)
                {
                    UnityEngine.Object.Destroy(sprite);
                }
            }
            CachedSprites.Clear();
            CachedTextures.Clear();

            for (int i = 0; i < OwnedTextures.Count; i++)
            {
                if (OwnedTextures[i] != null)
                {
                    UnityEngine.Object.Destroy(OwnedTextures[i]);
                }
            }
            OwnedTextures.Clear();
        }
    }
}
