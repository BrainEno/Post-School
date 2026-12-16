using System;
using PostSchool.Ui.Design;
using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Ui.Menu
{
    /// <summary>
    /// Title screen. The narrow left-hand list follows the literary-RPG menu grammar the owner asked
    /// for; the right-hand card is a classroom register, not a copied dossier, and it shows the real
    /// contents of the selected save slot rather than decorative Latin text.
    /// </summary>
    public sealed class MainMenuView
    {
        private readonly GameObject _root;
        private readonly UiPanelMotion _motion;
        private readonly RawImage _backdrop;
        private readonly Button _continueButton;
        private readonly Text _continueLabel;
        private readonly Text _recordTitle;
        private readonly Text _recordChapter;
        private readonly Text _recordDetail;
        private readonly Text _recordTime;
        private readonly Text _notice;
        private readonly Text _buildStamp;

        public MainMenuView(
            Transform canvas,
            Texture backdrop,
            Action onNewGame,
            Action onContinue,
            Action onOpenRecords,
            Action onSettings,
            Action onQuit)
        {
            _root = MenuWidgets.Panel(canvas, "Main Menu", Vector2.zero, Vector2.one,
                MenuPalette.Backdrop, raycastTarget: true).gameObject;
            _backdrop = MenuWidgets.Backdrop(_root.transform, "Painted Classroom", backdrop);
            MenuWidgets.Panel(_root.transform, "Ink Wash", Vector2.zero, Vector2.one,
                MenuPalette.WithAlpha(MenuPalette.Backdrop, 0.42f));
            _motion = DesignWidgets.AddMotion(_root);
            DesignWidgets.AddFrame(_root.transform, VisualIdentity.WithAlpha(VisualIdentity.Ochre, 0.24f), 0.0025f);

            // Two pasted strips and a marginal index give the title screen its own collage silhouette.
            // They are composition, not imported art, and never take pointer input.
            DesignWidgets.Strip(_root.transform, "Composition Strip A",
                new Vector2(0.425f, 0.835f), new Vector2(0.565f, 0.865f),
                VisualIdentity.WithAlpha(VisualIdentity.Ochre, 0.76f), -4f);
            DesignWidgets.Strip(_root.transform, "Composition Strip B",
                new Vector2(0.435f, 0.105f), new Vector2(0.55f, 0.128f),
                VisualIdentity.WithAlpha(VisualIdentity.Oxblood, 0.82f), 3f);
            MenuWidgets.Label(_root.transform, "Margin Index",
                new Vector2(0.958f, 0.14f), new Vector2(0.992f, 0.86f),
                "视觉档案\n01\n放学以后", 14, VisualIdentity.DimInk, TextAnchor.MiddleCenter);

            Image left = MenuWidgets.Panel(_root.transform, "Menu Column",
                new Vector2(0.045f, 0.06f), new Vector2(0.39f, 0.94f),
                MenuPalette.WithAlpha(MenuPalette.PaperShade, 0.93f));
            MenuWidgets.Rule(left.transform, "Oxblood Edge", new Vector2(0f, 0f), new Vector2(0.016f, 1f), MenuPalette.Oxblood);
            MenuWidgets.Rule(left.transform, "Title Rule", new Vector2(0.08f, 0.84f), new Vector2(0.94f, 0.846f), MenuPalette.Ochre);
            DesignWidgets.AddFrame(left.transform, VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.55f), 0.004f);
            MenuWidgets.Label(left.transform, "Title Overline",
                new Vector2(0.08f, 0.976f), new Vector2(0.94f, 0.996f),
                "原创文学 RPG  /  VISUAL DOSSIER 01", 12, VisualIdentity.Ochre, TextAnchor.MiddleLeft);

            MenuWidgets.Label(left.transform, "Game Title",
                new Vector2(0.08f, 0.855f), new Vector2(0.96f, 0.975f),
                "POST SCHOOL", 56, MenuPalette.Ink, TextAnchor.MiddleLeft, serif: true);
            MenuWidgets.Label(left.transform, "Subtitle",
                new Vector2(0.08f, 0.785f), new Vector2(0.96f, 0.845f),
                "放学以后 · 教室还亮着灯", 22, MenuPalette.MutedInk, TextAnchor.MiddleLeft, serif: true);
            MenuWidgets.Label(left.transform, "Draft Notice",
                new Vector2(0.08f, 0.735f), new Vector2(0.96f, 0.78f),
                "【界面占位文案 · 待作者审定】", 16, MenuPalette.DimInk);

            _continueButton = MenuWidgets.Button(left.transform, "Continue",
                new Vector2(0.08f, 0.625f), new Vector2(0.94f, 0.705f),
                "继续", 27, onContinue);
            _continueLabel = _continueButton.GetComponentInChildren<Text>();
            MenuWidgets.Button(left.transform, "New Game",
                new Vector2(0.08f, 0.535f), new Vector2(0.94f, 0.615f),
                "开始新游戏", 27, onNewGame);
            MenuWidgets.Button(left.transform, "Records",
                new Vector2(0.08f, 0.445f), new Vector2(0.94f, 0.525f),
                "读取记录", 27, onOpenRecords);
            MenuWidgets.Button(left.transform, "Settings",
                new Vector2(0.08f, 0.355f), new Vector2(0.94f, 0.435f),
                "设置", 27, onSettings);
            MenuWidgets.Button(left.transform, "Quit",
                new Vector2(0.08f, 0.265f), new Vector2(0.94f, 0.345f),
                "退出游戏", 27, onQuit);

            MenuWidgets.Rule(left.transform, "Bottom Rule",
                new Vector2(0.08f, 0.22f), new Vector2(0.94f, 0.223f), MenuPalette.Rule);
            _notice = MenuWidgets.Label(left.transform, "Menu Notice",
                new Vector2(0.08f, 0.075f), new Vector2(0.94f, 0.205f),
                "记录保存在本机；不上传，也不改动作者原文。", 18, MenuPalette.MutedInk, TextAnchor.UpperLeft);
            _buildStamp = MenuWidgets.Label(left.transform, "Build Stamp",
                new Vector2(0.08f, 0.015f), new Vector2(0.94f, 0.065f),
                "垂直切片 · 3D 教室原型", 15, MenuPalette.DimInk);

            Image card = MenuWidgets.Panel(_root.transform, "Class Register",
                new Vector2(0.59f, 0.14f), new Vector2(0.94f, 0.78f),
                MenuPalette.WithAlpha(MenuPalette.Paper, 0.91f));
            MenuWidgets.Rule(card.transform, "Card Top Rule", new Vector2(0.06f, 0.91f), new Vector2(0.94f, 0.917f), MenuPalette.Ochre);
            MenuWidgets.Rule(card.transform, "Card Left Rule", new Vector2(0.06f, 0.10f), new Vector2(0.064f, 0.91f), MenuPalette.Rule);
            DesignWidgets.AddFrame(card.transform, VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.8f), 0.004f);
            DesignWidgets.Strip(card.transform, "Register Tape",
                new Vector2(0.40f, 0.925f), new Vector2(0.62f, 0.965f),
                VisualIdentity.WithAlpha(VisualIdentity.Tape, 0.52f), -2f);
            MenuWidgets.Label(card.transform, "Register Index",
                new Vector2(0.74f, 0.80f), new Vector2(0.92f, 0.89f),
                "01 / 03", 16, VisualIdentity.Ochre, TextAnchor.MiddleRight);
            MenuWidgets.Label(card.transform, "Register Heading",
                new Vector2(0.10f, 0.80f), new Vector2(0.93f, 0.90f),
                "课 室 登 记 簿", 30, MenuPalette.Ink, TextAnchor.MiddleLeft, serif: true);
            _recordTitle = MenuWidgets.Label(card.transform, "Record Title",
                new Vector2(0.10f, 0.67f), new Vector2(0.93f, 0.78f),
                "最近记录", 24, MenuPalette.Ochre);
            _recordChapter = MenuWidgets.Label(card.transform, "Record Chapter",
                new Vector2(0.10f, 0.53f), new Vector2(0.93f, 0.66f),
                "【界面占位 · 待作者审定】", 23, MenuPalette.Ink, TextAnchor.UpperLeft);
            _recordDetail = MenuWidgets.Label(card.transform, "Record Detail",
                new Vector2(0.10f, 0.31f), new Vector2(0.93f, 0.51f),
                "尚无可读取的记录", 20, MenuPalette.MutedInk, TextAnchor.UpperLeft);
            MenuWidgets.Rule(card.transform, "Card Middle Rule",
                new Vector2(0.10f, 0.29f), new Vector2(0.93f, 0.293f), MenuPalette.Rule);
            _recordTime = MenuWidgets.Label(card.transform, "Record Time",
                new Vector2(0.10f, 0.18f), new Vector2(0.93f, 0.27f),
                "空记录位", 18, MenuPalette.DimInk);
            MenuWidgets.Label(card.transform, "Card Draft Notice",
                new Vector2(0.10f, 0.045f), new Vector2(0.93f, 0.14f),
                "记录卡文案为界面占位稿，不进入对白。", 16, MenuPalette.DimInk, TextAnchor.UpperLeft);

            MenuWidgets.Label(_root.transform, "Bottom Credit",
                new Vector2(0.59f, 0.055f), new Vector2(0.94f, 0.11f),
                "原创界面 · 未使用其他游戏的美术、字体或界面资产", 16, MenuPalette.DimInk, TextAnchor.MiddleRight);
        }

        public bool IsVisible => _root != null && _root.activeSelf;

        public void SetBackdrop(Texture texture)
        {
            if (_backdrop != null) _backdrop.texture = texture;
        }

        public void Show(bool visible)
        {
            bool wasVisible = _root.activeSelf;
            _root.SetActive(visible);
            if (visible && !wasVisible && _motion != null) _motion.PlayIntro();
        }

        public void SetNotice(string message)
        {
            if (_notice != null) _notice.text = message ?? string.Empty;
        }

        public void Refresh(GameSaveSummary[] summaries, int activeSlot)
        {
            GameSaveSummary selected = null;
            GameSaveSummary newest = null;
            for (int i = 0; i < summaries.Length; i++)
            {
                GameSaveSummary summary = summaries[i];
                if (summary.SlotIndex == activeSlot) selected = summary;
                if (summary.Exists && (newest == null || summary.LastWriteUtc > newest.LastWriteUtc)) newest = summary;
            }

            GameSaveSummary shown = selected != null && selected.Exists ? selected : newest;
            if (_continueButton != null)
            {
                bool canContinue = shown != null && shown.Exists && shown.Readable;
                _continueButton.interactable = canContinue;
                if (_continueLabel != null) _continueLabel.text = canContinue ? "继续 · 记录 " + shown.SlotIndex.ToString("00") : "继续 · 暂无记录";
            }

            if (shown == null)
            {
                _recordTitle.text = "最近记录 · 无";
                _recordChapter.text = "【界面占位 · 待作者审定】";
                _recordDetail.text = "从「开始新游戏」写下第一页。";
                _recordTime.text = "空记录位";
            }
            else
            {
                _recordTitle.text = "记录 " + shown.SlotIndex.ToString("00");
                _recordChapter.text = shown.ChapterLabel;
                _recordDetail.text = shown.DetailLabel;
                _recordTime.text = shown.TimeLabel;
            }

            if (_buildStamp != null) _buildStamp.text = "垂直切片 · 3D 教室原型 · 当前记录位 " + GameSaveCatalog.ClampSlot(activeSlot).ToString("00");
        }
    }
}
