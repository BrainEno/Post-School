using System;
using PostSchool.Ui.Design;
using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Ui.Menu
{
    /// <summary>
    /// In-game menu. It holds a named pause reason rather than writing <c>Time.timeScale</c> itself,
    /// so a conversation that was already paused is not resumed when the menu closes.
    /// </summary>
    public sealed class PauseMenuView
    {
        private readonly GameObject _root;
        private readonly UiPanelMotion _motion;
        private readonly Text _status;
        private readonly Text _returnLabel;
        private bool _returnArmed;

        public PauseMenuView(
            Transform canvas,
            Action onResume,
            Action onSave,
            Action onLoad,
            Action onSettings,
            Action onReturnToMenu)
        {
            _root = MenuWidgets.Panel(canvas, "Pause Menu", Vector2.zero, Vector2.one,
                MenuPalette.WithAlpha(MenuPalette.Backdrop, 0.78f), raycastTarget: true).gameObject;
            Image page = MenuWidgets.Panel(_root.transform, "Pause Page",
                new Vector2(0.33f, 0.08f), new Vector2(0.67f, 0.92f),
                MenuPalette.WithAlpha(MenuPalette.Paper, 0.97f));
            _motion = DesignWidgets.AddMotion(_root);
            MenuWidgets.Rule(page.transform, "Oxblood Edge", new Vector2(0f, 0f), new Vector2(0.022f, 1f), MenuPalette.Oxblood);
            MenuWidgets.Rule(page.transform, "Top Rule", new Vector2(0.08f, 0.88f), new Vector2(0.94f, 0.886f), MenuPalette.Ochre);
            DesignWidgets.AddFrame(page.transform, VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.75f), 0.006f);
            DesignWidgets.Strip(page.transform, "Pause Collage Strip",
                new Vector2(0.70f, 0.895f), new Vector2(0.93f, 0.925f),
                VisualIdentity.WithAlpha(VisualIdentity.Ochre, 0.64f), 3f);
            MenuWidgets.Label(page.transform, "Heading",
                new Vector2(0.09f, 0.77f), new Vector2(0.93f, 0.87f),
                "暂 停", 40, MenuPalette.Ink, TextAnchor.MiddleCenter, serif: true);
            MenuWidgets.Label(page.transform, "Subtitle",
                new Vector2(0.09f, 0.70f), new Vector2(0.93f, 0.76f),
                "放学以后 · 教室还在", 19, MenuPalette.MutedInk, TextAnchor.MiddleCenter, serif: true);

            MenuWidgets.Button(page.transform, "Resume",
                new Vector2(0.10f, 0.585f), new Vector2(0.91f, 0.665f),
                "继续游戏", 24, onResume);
            MenuWidgets.Button(page.transform, "Save Game",
                new Vector2(0.10f, 0.495f), new Vector2(0.91f, 0.575f),
                "保存游戏", 24, onSave);
            MenuWidgets.Button(page.transform, "Load Game",
                new Vector2(0.10f, 0.405f), new Vector2(0.91f, 0.485f),
                "读取记录", 24, onLoad);
            MenuWidgets.Button(page.transform, "Settings",
                new Vector2(0.10f, 0.315f), new Vector2(0.91f, 0.395f),
                "设置", 24, onSettings);
            Button returnButton = MenuWidgets.Button(page.transform, "Return To Main Menu",
                new Vector2(0.10f, 0.225f), new Vector2(0.91f, 0.305f),
                "返回主菜单", 24, () => ArmReturn(onReturnToMenu),
                MenuPalette.WithAlpha(MenuPalette.Oxblood, 0.80f));
            _returnLabel = returnButton.GetComponentInChildren<Text>();

            MenuWidgets.Rule(page.transform, "Bottom Rule",
                new Vector2(0.10f, 0.19f), new Vector2(0.91f, 0.193f), MenuPalette.Rule);
            _status = MenuWidgets.Label(page.transform, "Pause Status",
                new Vector2(0.10f, 0.055f), new Vector2(0.91f, 0.17f),
                "Esc 返回教室 · 未保存的进度不会自动写入", 17, MenuPalette.MutedInk, TextAnchor.UpperLeft);
            MenuWidgets.Label(page.transform, "Draft Notice",
                new Vector2(0.10f, 0.015f), new Vector2(0.91f, 0.05f),
                "【界面占位文案 · 待作者审定】", 14, MenuPalette.DimInk, TextAnchor.MiddleCenter);
            _root.SetActive(false);
        }

        public bool IsVisible => _root != null && _root.activeSelf;

        public bool ReturnArmed => _returnArmed;

        public void Show(bool visible)
        {
            bool wasVisible = _root.activeSelf;
            _root.SetActive(visible);
            if (visible)
            {
                DisarmReturn();
                _status.text = "Esc 返回教室 · 未保存的进度不会自动写入";
                if (!wasVisible && _motion != null) _motion.PlayIntro();
            }
        }

        public void SetStatus(string message)
        {
            if (_status != null) _status.text = message ?? string.Empty;
        }

        private void ArmReturn(Action onReturnToMenu)
        {
            if (!_returnArmed)
            {
                _returnArmed = true;
                _returnLabel.text = "确认返回 · 未保存进度将丢失";
                _status.text = "再点一次返回主菜单；或按 Esc / 继续游戏取消。";
                return;
            }

            DisarmReturn();
            if (onReturnToMenu != null) onReturnToMenu();
        }

        private void DisarmReturn()
        {
            _returnArmed = false;
            if (_returnLabel != null) _returnLabel.text = "返回主菜单";
        }
    }
}
