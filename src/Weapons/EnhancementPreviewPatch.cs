using System;
using HarmonyLib;
using UnityEngine;

namespace alcharmnine
{
    // 反编译核实：UI_WeaponEnhancementButton.SetWeaponMethod 以
    // bigWeaponImage.rectTransform.sizeDelta = sprite.rect.size（原始像素，不考虑 PPU）显示预览，
    // 且使用的是 WeaponEntity.icon（bigIcon 未被任何 UI 引用）。
    // 我们的高分辨率图标像素尺寸远大于原版像素风图标，因此对 CHARM 武器按原版模板图标像素高度等比缩放。
    [HarmonyPatch(typeof(UI_WeaponEnhancementButton), nameof(UI_WeaponEnhancementButton.SetWeaponMethod))]
    internal static class EnhancementPreviewPatch
    {
        private static void Postfix(UI_WeaponEnhancementButton __instance, EnhancementMetadata enhancementMetadata)
        {
            try
            {
                WeaponEntity enhanced = enhancementMetadata != null ? enhancementMetadata.enhanced : null;
                if (enhanced == null || !ModConstants.IsCharmWeapon(enhanced.id) || __instance.bigWeaponImage == null)
                {
                    return;
                }

                Sprite sprite = __instance.bigWeaponImage.sprite;
                float templateHeight = WeaponRegistry.TemplateIconPixelHeight;
                if (sprite == null || templateHeight <= 0f || sprite.rect.height <= 0f)
                {
                    return;
                }

                // 原生 16 PPU 长柄像素图标高度约 31~32px，仅在超出合理上限时等比缩小，避免把细长像素压糊
                float maxAllowedHeight = Mathf.Min(templateHeight * 2.0f, ModConstants.EnhancementPreviewMaxSize);
                if (sprite.rect.height > maxAllowedHeight)
                {
                    float scale = maxAllowedHeight / sprite.rect.height;
                    __instance.bigWeaponImage.rectTransform.sizeDelta = sprite.rect.size * scale;
                }
            }
            catch (Exception ex)
            {
                int enhancedId = enhancementMetadata != null && enhancementMetadata.enhanced != null ? enhancementMetadata.enhanced.id : -1;
                Debug.LogError($"{ModConstants.LogPrefix} 修正升阶预览图尺寸失败 (ui={(__instance != null ? __instance.name : "null")}, weaponId={enhancedId}): {ex}");
            }
        }
    }
}
