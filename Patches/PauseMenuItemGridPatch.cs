using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace IssaPlugin.Patches
{
    [HarmonyPatch(typeof(PauseMenu), "Awake")]
    static class PauseMenuItemGridAwakePatch
    {
        static void Postfix(PauseMenu __instance)
        {
            PauseMenuItemGridPatch.ApplyGridColumns(__instance);
        }
    }

    [HarmonyPatch(typeof(PauseMenu), "PauseInternal")]
    static class PauseMenuItemGridPausePatch
    {
        static void Postfix(PauseMenu __instance)
        {
            PauseMenuItemGridPatch.ApplyGridColumns(__instance);
        }
    }

    static class PauseMenuItemGridPatch
    {
        private static readonly FieldInfo AllItemProbabilitiesField =
            AccessTools.Field(typeof(PauseMenu), "allItemProbabilities");
        private static readonly FieldInfo ItemProbabilityTemplateField =
            AccessTools.Field(typeof(PauseMenu), "itemProbabilityTemplate");
        private static readonly FieldInfo ResumeButtonField =
            AccessTools.Field(typeof(PauseMenu), "resumeButton");

        private static int _lastAppliedColumns;
        private static Vector2 _originalCellSize;
        private static Vector2 _originalSpacing;
        private static bool _savedOriginals;

        public static void ApplyGridColumns(PauseMenu instance)
        {
            int columns = ModConfig.Global.PauseMenuItemGridColumns.Value;
            if (columns == _lastAppliedColumns)
                return;

            var template = (GameObject)ItemProbabilityTemplateField.GetValue(instance);
            if (template == null)
                return;

            Transform container = template.transform.parent;
            if (container == null)
                return;

            var grid = container.GetComponent<GridLayoutGroup>();
            if (grid != null)
            {
                if (!_savedOriginals)
                {
                    _originalCellSize = grid.cellSize;
                    _originalSpacing = grid.spacing;
                    _savedOriginals = true;
                }

                grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                grid.constraintCount = columns;
                grid.cellSize = _originalCellSize;
                grid.spacing = _originalSpacing;

                ExpandContainer(container, grid, columns);
            }

            RebuildNavigation(instance, columns);
            _lastAppliedColumns = columns;
        }

        private static void ExpandContainer(Transform container, GridLayoutGroup grid, int columns)
        {
            float neededWidth = columns * grid.cellSize.x
                + (columns - 1) * grid.spacing.x
                + grid.padding.left + grid.padding.right;

            var rt = container.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, neededWidth);
                rt.anchorMin = new Vector2(0f, rt.anchorMin.y);
                rt.anchorMax = new Vector2(1f, rt.anchorMax.y);
                rt.offsetMin = new Vector2(0f, rt.offsetMin.y);
                rt.offsetMax = new Vector2(0f, rt.offsetMax.y);
            }

            for (Transform t = container; t != null; t = t.parent)
            {
                var le = t.GetComponent<LayoutElement>();
                if (le != null)
                {
                    if (le.preferredWidth >= 0f)
                        le.preferredWidth = -1f;
                    if (le.minWidth >= 0f && le.minWidth < neededWidth)
                        le.minWidth = -1f;
                }

                var csf = t.GetComponent<ContentSizeFitter>();
                if (csf != null && csf.horizontalFit == ContentSizeFitter.FitMode.Unconstrained)
                    csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

                if (t.GetComponent<PauseMenu>() != null)
                    break;
            }
        }

        private static void RebuildNavigation(PauseMenu instance, int columns)
        {
            var items = (GameObject[])AllItemProbabilitiesField.GetValue(instance);
            var resumeButton = (Button)ResumeButtonField.GetValue(instance);
            if (items == null || resumeButton == null)
                return;

            int count = items.Length;
            for (int k = 0; k < count; k++)
            {
                var btn = items[k].GetComponent<Button>();
                if (btn == null)
                    continue;

                Navigation nav = btn.navigation;
                nav.mode = Navigation.Mode.Explicit;

                nav.selectOnUp = k >= columns
                    ? items[k - columns].GetComponent<Button>()
                    : null;

                nav.selectOnDown = k + columns < count
                    ? items[k + columns].GetComponent<Button>()
                    : resumeButton;

                nav.selectOnLeft = k > 0
                    ? items[k - 1].GetComponent<Button>()
                    : null;

                nav.selectOnRight = k < count - 1
                    ? items[k + 1].GetComponent<Button>()
                    : null;

                btn.navigation = nav;
            }

            Navigation resumeNav = resumeButton.navigation;
            resumeNav.selectOnUp = items[count - 1].GetComponent<Button>();
            resumeButton.navigation = resumeNav;
        }
    }
}
