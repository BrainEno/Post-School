using System;
using System.Collections.Generic;
using PostSchool.Ui.Design;
using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Ui.Menu
{
    /// <summary>
    /// Title screen. Three large primary actions — 开始游戏 / 加载游戏 / 设置 — each open a real
    /// sub-page (three record slots, a load page with live save metadata, and preferences that are
    /// consumed by the game). 继续 and 退出游戏 are deliberately smaller secondary actions, not
    /// competing primary rows. The right-hand register spells out what each primary action contains
    /// and then shows the actual most-recent save; nothing on this page is a dead button.
    ///
    /// Object names under "Menu Column" stay stable (New Game / Records / Settings / Continue / Quit)
    /// because PlayMode tests, the capture driver and the Player build click them by hierarchy path.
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

            // Two pasted strips and a marginal index: composition, not imported art, never pointer input.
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
            MenuWidgets.Rule(left.transform, "Title Rule", new Vector2(0.08f, 0.715f), new Vector2(0.94f, 0.721f), MenuPalette.Ochre);
            DesignWidgets.AddFrame(left.transform, VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.55f), 0.004f);
            MenuWidgets.Label(left.transform, "Title Overline",
                new Vector2(0.08f, 0.965f), new Vector2(0.94f, 0.996f),
                "原创文学 RPG  /  VISUAL DOSSIER 01", 12, VisualIdentity.Ochre, TextAnchor.MiddleLeft);
            MenuWidgets.Label(left.transform, "Game Title",
                new Vector2(0.08f, 0.855f), new Vector2(0.96f, 0.965f),
                "POST SCHOOL", 56, MenuPalette.Ink, TextAnchor.MiddleLeft, serif: true);
            MenuWidgets.Label(left.transform, "Subtitle",
                new Vector2(0.08f, 0.785f), new Vector2(0.96f, 0.845f),
                "放学以后 · 教室还亮着灯", 22, MenuPalette.MutedInk, TextAnchor.MiddleLeft, serif: true);
            MenuWidgets.Label(left.transform, "Draft Notice",
                new Vector2(0.08f, 0.728f), new Vector2(0.96f, 0.778f),
                "【界面占位文案 · 待作者审定】", 16, MenuPalette.DimInk);

            // Three primary actions. Each is a real uGUI Button with pointer, keyboard, focus, press
            // and disabled states, and each opens working content.
            Button newGame = Manual(MenuWidgets.Button(left.transform, "New Game",
                new Vector2(0.08f, 0.575f), new Vector2(0.94f, 0.685f),
                "开始游戏", 30, onNewGame));
            Button records = Manual(MenuWidgets.Button(left.transform, "Records",
                new Vector2(0.08f, 0.455f), new Vector2(0.94f, 0.565f),
                "加载游戏", 30, onOpenRecords));
            Button settings = Manual(MenuWidgets.Button(left.transform, "Settings",
                new Vector2(0.08f, 0.335f), new Vector2(0.94f, 0.445f),
                "设置", 30, onSettings));

            MenuWidgets.Label(left.transform, "Primary Caption",
                new Vector2(0.08f, 0.298f), new Vector2(0.94f, 0.332f),
                "三项主选 · 点选后进入真实子页面", 14, VisualIdentity.DimInk);
            MenuWidgets.Rule(left.transform, "Secondary Rule",
                new Vector2(0.08f, 0.285f), new Vector2(0.94f, 0.287f), MenuPalette.Rule);

            _continueButton = Manual(MenuWidgets.Button(left.transform, "Continue",
                new Vector2(0.08f, 0.205f), new Vector2(0.94f, 0.275f),
                "继续 · 暂无记录", 20, onContinue));
            _continueLabel = _continueButton.GetComponentInChildren<Text>();
            Button quit = Manual(MenuWidgets.Button(left.transform, "Quit",
                new Vector2(0.08f, 0.12f), new Vector2(0.94f, 0.19f),
                "退出游戏", 20, onQuit));

            MenuWidgets.Rule(left.transform, "Bottom Rule",
                new Vector2(0.08f, 0.105f), new Vector2(0.94f, 0.107f), MenuPalette.Rule);
            _notice = MenuWidgets.Label(left.transform, "Menu Notice",
                new Vector2(0.08f, 0.045f), new Vector2(0.94f, 0.10f),
                "记录保存在本机；不上传，也不改动作者原文。", 16, MenuPalette.MutedInk, TextAnchor.UpperLeft);
            _buildStamp = MenuWidgets.Label(left.transform, "Build Stamp",
                new Vector2(0.08f, 0.012f), new Vector2(0.94f, 0.045f),
                "垂直切片 · 3D 教室原型", 14, MenuPalette.DimInk);

            // Explicit arrow/Enter navigation. Automatic uGUI navigation is disabled on these five
            // buttons so the Input System's move action cannot fight this component for the order.
            MenuKeyboardNavigation navigation = _root.AddComponent<MenuKeyboardNavigation>();
            navigation.Configure(new List<Button> { newGame, records, settings, _continueButton, quit });

            Image card = MenuWidgets.Panel(_root.transform, "Class Register",
                new Vector2(0.57f, 0.10f), new Vector2(0.94f, 0.88f),
                MenuPalette.WithAlpha(MenuPalette.Paper, 0.91f));
            MenuWidgets.Rule(card.transform, "Card Top Rule", new Vector2(0.06f, 0.915f), new Vector2(0.94f, 0.919f), MenuPalette.Ochre);
            MenuWidgets.Rule(card.transform, "Card Left Rule", new Vector2(0.06f, 0.06f), new Vector2(0.064f, 0.92f), MenuPalette.Rule);
            DesignWidgets.AddFrame(card.transform, VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.8f), 0.004f);
            DesignWidgets.Strip(card.transform, "Register Tape",
                new Vector2(0.40f, 0.925f), new Vector2(0.62f, 0.965f),
                VisualIdentity.WithAlpha(VisualIdentity.Tape, 0.52f), -2f);
            MenuWidgets.Label(card.transform, "Register Index",
                new Vector2(0.74f, 0.81f), new Vector2(0.92f, 0.89f),
                "01 / 03", 16, VisualIdentity.Ochre, TextAnchor.MiddleRight);
            MenuWidgets.Label(card.transform, "Register Heading",
                new Vector2(0.10f, 0.81f), new Vector2(0.72f, 0.90f),
                "课 室 登 记 簿", 30, MenuPalette.Ink, TextAnchor.MiddleLeft, serif: true);
            MenuWidgets.Rule(card.transform, "Card Contents Rule",
                new Vector2(0.08f, 0.785f), new Vector2(0.92f, 0.788f), MenuPalette.Rule);

            ContentRow(card.transform, "01", "开始游戏", "新游戏 · 选择三个记录位之一，空位直接开始", 0.665f);
            ContentRow(card.transform, "02", "加载游戏", "读取角色、经验与故事标记；不回到某一句对白", 0.515f);
            ContentRow(card.transform, "03", "设置", "对白字号、主音量、画质、全屏、分辨率、机位与提示", 0.365f);

            MenuWidgets.Rule(card.transform, "Card Middle Rule",
                new Vector2(0.08f, 0.305f), new Vector2(0.92f, 0.308f), MenuPalette.Rule);
            MenuWidgets.Label(card.transform, "Record Overline",
                new Vector2(0.08f, 0.265f), new Vector2(0.92f, 0.30f),
                "本机最近记录 · 实时读取", 14, VisualIdentity.Ochre);
            _recordTitle = MenuWidgets.Label(card.transform, "Record Title",
                new Vector2(0.08f, 0.215f), new Vector2(0.92f, 0.265f),
                "最近记录", 22, MenuPalette.Ochre);
            _recordChapter = MenuWidgets.Label(card.transform, "Record Chapter",
                new Vector2(0.08f, 0.155f), new Vector2(0.92f, 0.215f),
                "【界面占位 · 待作者审定】", 20, MenuPalette.Ink, TextAnchor.UpperLeft);
            _recordDetail = MenuWidgets.Label(card.transform, "Record Detail",
                new Vector2(0.08f, 0.085f), new Vector2(0.92f, 0.155f),
                "尚无可读取的记录", 18, MenuPalette.MutedInk, TextAnchor.UpperLeft);
            _recordTime = MenuWidgets.Label(card.transform, "Record Time",
                new Vector2(0.08f, 0.045f), new Vector2(0.92f, 0.085f),
                "空记录位", 16, MenuPalette.DimInk);
            MenuWidgets.Label(card.transform, "Card Draft Notice",
                new Vector2(0.08f, 0.012f), new Vector2(0.92f, 0.045f),
                "记录卡文案为界面占位稿，不进入对白。", 14, MenuPalette.DimInk, TextAnchor.UpperLeft);

            MenuWidgets.Label(_root.transform, "Keyboard Hint",
                new Vector2(0.42f, 0.018f), new Vector2(0.94f, 0.058f),
                "↑↓ / W S 选择 · Enter 确认 · Esc 返回", 16, VisualIdentity.DimInk, TextAnchor.MiddleRight);
            MenuWidgets.Label(_root.transform, "Bottom Credit",
                new Vector2(0.42f, 0.058f), new Vector2(0.94f, 0.098f),
                "原创界面 · 未使用其他游戏的美术、字体或界面资产", 15, MenuPalette.DimInk, TextAnchor.MiddleRight);
        }

        private static Button Manual(Button button)
        {
            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            return button;
        }

        private static void ContentRow(Transform card, string number, string title, string detail, float top)
        {
            MenuWidgets.Label(card, "Content Number " + number,
                new Vector2(0.08f, top), new Vector2(0.16f, top + 0.085f),
                number, 20, VisualIdentity.Ochre, TextAnchor.MiddleLeft, serif: true);
            MenuWidgets.Label(card, "Content Title " + number,
                new Vector2(0.17f, top + 0.030f), new Vector2(0.92f, top + 0.085f),
                title, 22, MenuPalette.Ink, TextAnchor.MiddleLeft, serif: true);
            MenuWidgets.Label(card, "Content Detail " + number,
                new Vector2(0.17f, top - 0.032f), new Vector2(0.92f, top + 0.030f),
                detail, 15, MenuPalette.MutedInk, TextAnchor.MiddleLeft);
            MenuWidgets.Rule(card, "Content Rule " + number,
                new Vector2(0.08f, top - 0.045f), new Vector2(0.92f, top - 0.043f), MenuPalette.Rule);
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
                _recordDetail.text = "从「开始游戏」写下第一页。";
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
