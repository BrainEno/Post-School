using System;
using PostSchool.Ui.Design;
using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Ui.Menu
{
    /// <summary>
    /// Every control here writes a preference that a real system reads: dialogue size, global volume,
    /// URP quality, fullscreen/resolution in a Player, authored fixed shots and the loading hints.
    /// There is no decorative slider whose value is thrown away when the panel closes.
    /// </summary>
    public sealed class SettingsView
    {
        private readonly GameObject _root;
        private readonly UiPanelMotion _motion;
        private readonly Text _fontValue;
        private readonly Text _volumeValue;
        private readonly Text _qualityValue;
        private readonly Text _fullScreenValue;
        private readonly Text _resolutionValue;
        private readonly Text _cutsValue;
        private readonly Text _hintsValue;
        private readonly Text _status;
        private bool _subscribed;

        public event Action Closed;

        public SettingsView(Transform canvas, Action onClose)
        {
            _root = MenuWidgets.Panel(canvas, "Settings", Vector2.zero, Vector2.one,
                MenuPalette.WithAlpha(MenuPalette.Backdrop, 0.93f), raycastTarget: true).gameObject;
            _motion = DesignWidgets.AddMotion(_root);
            Image page = MenuWidgets.Panel(_root.transform, "Settings Page",
                new Vector2(0.20f, 0.07f), new Vector2(0.80f, 0.93f),
                MenuPalette.WithAlpha(MenuPalette.Paper, 0.98f));
            MenuWidgets.Rule(page.transform, "Top Rule", new Vector2(0.05f, 0.90f), new Vector2(0.95f, 0.906f), MenuPalette.Ochre);
            MenuWidgets.Rule(page.transform, "Left Rule", new Vector2(0.05f, 0.09f), new Vector2(0.053f, 0.90f), MenuPalette.Rule);
            DesignWidgets.AddFrame(page.transform, VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.75f), 0.004f);
            DesignWidgets.Strip(page.transform, "Settings Collage Strip",
                new Vector2(0.76f, 0.915f), new Vector2(0.94f, 0.945f),
                VisualIdentity.WithAlpha(VisualIdentity.Oxblood, 0.72f), -2f);
            MenuWidgets.Label(page.transform, "Heading",
                new Vector2(0.08f, 0.80f), new Vector2(0.72f, 0.89f),
                "设置", 36, MenuPalette.Ink, TextAnchor.MiddleLeft, serif: true);
            MenuWidgets.Label(page.transform, "Draft Notice",
                new Vector2(0.08f, 0.735f), new Vector2(0.92f, 0.79f),
                "【界面占位文案 · 待作者审定】更改会立即保存并应用。", 17, MenuPalette.DimInk);

            _fontValue = Row(page.transform, 0.66f, "对白字号", "A−", "A+", DecreaseFontSize, IncreaseFontSize, out _);
            _volumeValue = Row(page.transform, 0.575f, "主音量", "−", "+", DecreaseVolume, IncreaseVolume, out _);
            _qualityValue = Row(page.transform, 0.49f, "画质", "较低", "较高", DecreaseQuality, IncreaseQuality, out _);
            _fullScreenValue = Row(page.transform, 0.405f, "全屏", "切换", "切换", ToggleFullScreen, ToggleFullScreen, out _);
            _resolutionValue = Row(page.transform, 0.32f, "分辨率", "上一项", "下一项", PreviousResolution, NextResolution, out _);
            _cutsValue = Row(page.transform, 0.235f, "固定机位切换", "切换", "切换", ToggleCuts, ToggleCuts, out _);
            _hintsValue = Row(page.transform, 0.15f, "加载页提示", "切换", "切换", ToggleHints, ToggleHints, out _);

            // The seven rows leave the bottom of the page for the two actions. Everything stays
            // inside the paper card; a control anchored outside it would be invisible at 16:9.
            MenuWidgets.Button(page.transform, "Restore Defaults",
                new Vector2(0.08f, 0.015f), new Vector2(0.42f, 0.065f),
                "恢复默认", 18, RestoreDefaults, MenuPalette.WithAlpha(MenuPalette.Oxblood, 0.78f));
            MenuWidgets.Button(page.transform, "Back",
                new Vector2(0.58f, 0.015f), new Vector2(0.92f, 0.065f),
                "返回", 18, () => Close());
            _status = MenuWidgets.Label(page.transform, "Status",
                new Vector2(0.08f, 0.695f), new Vector2(0.92f, 0.735f),
                string.Empty, 15, MenuPalette.DimInk);

            if (onClose != null) Closed += onClose;
            GamePreferences.Changed += RefreshFromCurrent;
            _subscribed = true;
            RefreshFromCurrent();
            _root.SetActive(false);
        }

        public bool IsVisible => _root != null && _root.activeSelf;

        public void Show(bool visible)
        {
            bool wasVisible = _root.activeSelf;
            _root.SetActive(visible);
            if (visible)
            {
                RefreshFromCurrent();
                if (!wasVisible && _motion != null) _motion.PlayIntro();
            }
        }

        public void Close()
        {
            _root.SetActive(false);
            Action closed = Closed;
            if (closed != null) closed.Invoke();
        }

        public void Dispose()
        {
            if (!_subscribed) return;
            GamePreferences.Changed -= RefreshFromCurrent;
            _subscribed = false;
        }

        private Text Row(Transform page, float top, string title, string leftLabel, string rightLabel,
            Action leftAction, Action rightAction, out Button rightButton)
        {
            float bottom = top - 0.07f;
            MenuWidgets.Label(page, title, new Vector2(0.08f, bottom), new Vector2(0.39f, top),
                title, 21, MenuPalette.Ink);
            Text value = MenuWidgets.Label(page, title + " Value",
                new Vector2(0.40f, bottom), new Vector2(0.68f, top),
                string.Empty, 20, MenuPalette.Ochre, TextAnchor.MiddleCenter);
            MenuWidgets.Button(page, title + " Decrease",
                new Vector2(0.70f, bottom), new Vector2(0.81f, top),
                leftLabel, 18, leftAction);
            rightButton = MenuWidgets.Button(page, title + " Increase",
                new Vector2(0.83f, bottom), new Vector2(0.94f, top),
                rightLabel, 18, rightAction);
            MenuWidgets.Rule(page, title + " Rule",
                new Vector2(0.08f, bottom - 0.008f), new Vector2(0.94f, bottom - 0.005f), MenuPalette.Rule);
            return value;
        }

        private void RefreshFromCurrent()
        {
            GamePreferencesData data = GamePreferences.Current;
            _fontValue.text = data.dialogueFontSize + " px  ·  A− / A+";
            _volumeValue.text = Mathf.RoundToInt(data.masterVolume * 100f) + "%";
            _qualityValue.text = GamePreferences.QualityLabel(data.qualityLevel);
            _fullScreenValue.text = data.fullScreen ? "开" : "关" + (Application.isEditor ? "  ·  Player 中生效" : "");
            _resolutionValue.text = GamePreferences.ResolutionLabel(data.resolutionIndex)
                + (Application.isEditor ? "  ·  Player 中生效" : "");
            _cutsValue.text = data.enableCameraCuts ? "开" : "关";
            _hintsValue.text = data.showLoadingHints ? "开" : "关";
            if (_status != null) _status.text = "设置文件：" + GamePreferences.DefaultPath;
        }

        private void IncreaseFontSize()
        {
            GamePreferences.SetDialogueFontSize(GamePreferences.Current.dialogueFontSize + 2);
            Note("对白字号已更新；当前打开的对白也会同步。");
        }

        private void DecreaseFontSize()
        {
            GamePreferences.SetDialogueFontSize(GamePreferences.Current.dialogueFontSize - 2);
            Note("对白字号已更新；当前打开的对白也会同步。");
        }

        private void IncreaseVolume()
        {
            GamePreferences.SetMasterVolume(GamePreferences.Current.masterVolume + GamePreferences.VolumeStep);
            Note("主音量已更新。");
        }

        private void DecreaseVolume()
        {
            GamePreferences.SetMasterVolume(GamePreferences.Current.masterVolume - GamePreferences.VolumeStep);
            Note("主音量已更新。");
        }

        private void IncreaseQuality()
        {
            int count = Mathf.Max(1, QualitySettings.names.Length);
            GamePreferences.SetQualityLevel((GamePreferences.Current.qualityLevel + 1) % count);
            Note("画质已更新。");
        }

        private void DecreaseQuality()
        {
            int count = Mathf.Max(1, QualitySettings.names.Length);
            GamePreferences.SetQualityLevel((GamePreferences.Current.qualityLevel - 1 + count) % count);
            Note("画质已更新。");
        }

        private void ToggleFullScreen()
        {
            GamePreferences.SetFullScreen(!GamePreferences.Current.fullScreen);
            Note(Application.isEditor ? "已保存；Editor 内不改动 Game 视图尺寸。" : "全屏状态已更新。");
        }

        private void NextResolution()
        {
            int count = Screen.resolutions.Length;
            if (count == 0) return;
            int current = GamePreferences.Current.resolutionIndex;
            GamePreferences.SetResolutionIndex(current < 0 ? 0 : (current + 1) % count);
            Note(Application.isEditor ? "已保存；Player 中应用分辨率。" : "分辨率已更新。");
        }

        private void PreviousResolution()
        {
            int count = Screen.resolutions.Length;
            if (count == 0) return;
            int current = GamePreferences.Current.resolutionIndex;
            GamePreferences.SetResolutionIndex(current < 0 ? count - 1 : (current - 1 + count) % count);
            Note(Application.isEditor ? "已保存；Player 中应用分辨率。" : "分辨率已更新。");
        }

        private void ToggleCuts()
        {
            GamePreferences.SetCameraCuts(!GamePreferences.Current.enableCameraCuts);
            Note("固定机位切换已更新。");
        }

        private void ToggleHints()
        {
            GamePreferences.SetLoadingHints(!GamePreferences.Current.showLoadingHints);
            Note("加载页提示已更新。");
        }

        private void RestoreDefaults()
        {
            GamePreferences.SetDefaults();
            Note("已恢复默认设置。");
        }

        private void Note(string message)
        {
            if (_status != null) _status.text = message + "  设置文件：" + GamePreferences.DefaultPath;
        }
    }
}
