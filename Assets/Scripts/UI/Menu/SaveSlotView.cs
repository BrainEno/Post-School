using System;
using PostSchool.Ui.Design;
using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Ui.Menu
{
    public enum SaveSlotAction
    {
        NewGame,
        LoadGame,
        SaveGame,
    }

    /// <summary>
    /// The three-record page used for starting, loading and saving. An occupied slot is never
    /// overwritten on the first click: the second row of buttons is an explicit confirmation. An
    /// unreadable save can be selected for a new game but cannot be loaded into the classroom.
    /// </summary>
    public sealed class SaveSlotView
    {
        private readonly GameObject _root;
        private readonly Text _heading;
        private readonly Text _description;
        private readonly Text _status;
        private readonly Button[] _slotButtons = new Button[GameSaveCatalog.SlotCount];
        private readonly Text[] _slotLabels = new Text[GameSaveCatalog.SlotCount];
        private readonly GameObject _confirmation;
        private readonly Button _confirmButton;
        private readonly Button _cancelButton;
        private readonly Text _confirmLabel;
        private GameSaveSummary[] _summaries = new GameSaveSummary[0];
        private SaveSlotAction _action;
        private int _selectedSlot;
        private bool _awaitingConfirmation;

        public event Action<int, SaveSlotAction> Confirmed;
        public event Action Cancelled;

        public SaveSlotView(Transform canvas)
        {
            _root = MenuWidgets.Panel(canvas, "Record Slots", Vector2.zero, Vector2.one,
                MenuPalette.WithAlpha(MenuPalette.Backdrop, 0.92f), raycastTarget: true).gameObject;
            Image page = MenuWidgets.Panel(_root.transform, "Record Page",
                new Vector2(0.17f, 0.10f), new Vector2(0.83f, 0.90f),
                MenuPalette.WithAlpha(MenuPalette.Paper, 0.98f));
            DesignWidgets.AddMotion(_root);
            MenuWidgets.Rule(page.transform, "Top Rule", new Vector2(0.05f, 0.90f), new Vector2(0.95f, 0.906f), MenuPalette.Ochre);
            MenuWidgets.Rule(page.transform, "Left Rule", new Vector2(0.05f, 0.08f), new Vector2(0.053f, 0.90f), MenuPalette.Rule);
            DesignWidgets.AddFrame(page.transform,
                VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.75f), 0.004f);
            DesignWidgets.Strip(page.transform, "Record Collage Strip",
                new Vector2(0.76f, 0.915f), new Vector2(0.94f, 0.945f),
                VisualIdentity.WithAlpha(VisualIdentity.Ochre, 0.58f), 2f);

            _heading = MenuWidgets.Label(page.transform, "Heading",
                new Vector2(0.08f, 0.80f), new Vector2(0.76f, 0.89f),
                "记录", 36, MenuPalette.Ink, TextAnchor.MiddleLeft, serif: true);
            _description = MenuWidgets.Label(page.transform, "Description",
                new Vector2(0.08f, 0.71f), new Vector2(0.92f, 0.79f),
                "选择记录位", 19, MenuPalette.MutedInk);
            MenuWidgets.Button(page.transform, "Close Records",
                new Vector2(0.82f, 0.81f), new Vector2(0.94f, 0.88f),
                "返回", 19, () => Close());

            for (int i = 0; i < GameSaveCatalog.SlotCount; i++)
            {
                int slot = i + 1;
                float top = 0.665f - i * 0.17f;
                float bottom = top - 0.145f;
                Button button = MenuWidgets.Button(page.transform, "Slot " + slot.ToString("00"),
                    new Vector2(0.08f, bottom), new Vector2(0.92f, top),
                    "记录 " + slot.ToString("00"), 22, () => Select(slot),
                    MenuPalette.WithAlpha(MenuPalette.PaperShade, 0.96f));
                _slotButtons[i] = button;
                _slotLabels[i] = button.GetComponentInChildren<Text>();
            }

            _confirmation = MenuWidgets.Panel(page.transform, "Confirmation Row",
                new Vector2(0.08f, 0.115f), new Vector2(0.92f, 0.245f),
                MenuPalette.WithAlpha(MenuPalette.Oxblood, 0.30f)).gameObject;
            _confirmLabel = MenuWidgets.Label(_confirmation.transform, "Confirmation Text",
                new Vector2(0.02f, 0.48f), new Vector2(0.68f, 0.96f),
                "确认覆盖？", 19, MenuPalette.Ink);
            _confirmButton = MenuWidgets.Button(_confirmation.transform, "Confirm",
                new Vector2(0.70f, 0.16f), new Vector2(0.86f, 0.82f),
                "确认", 20, ConfirmSelection, MenuPalette.Oxblood);
            _cancelButton = MenuWidgets.Button(_confirmation.transform, "Cancel",
                new Vector2(0.88f, 0.16f), new Vector2(0.99f, 0.82f),
                "取消", 20, CancelSelection);
            _confirmation.SetActive(false);

            _status = MenuWidgets.Label(page.transform, "Status",
                new Vector2(0.08f, 0.025f), new Vector2(0.92f, 0.10f),
                "记录文案为界面占位稿；存档内容由角色与故事模型校验。", 16, MenuPalette.DimInk);
        }

        public bool IsVisible => _root != null && _root.activeSelf;

        public SaveSlotAction CurrentAction => _action;

        public int SelectedSlot => _selectedSlot;

        public bool AwaitingConfirmation => _awaitingConfirmation;

        public void Open(SaveSlotAction action, GameSaveSummary[] summaries)
        {
            _action = action;
            _summaries = summaries ?? new GameSaveSummary[0];
            _awaitingConfirmation = false;
            _selectedSlot = 0;
            _root.SetActive(true);
            _confirmation.SetActive(false);
            switch (action)
            {
                case SaveSlotAction.NewGame:
                    _heading.text = "开始新游戏 · 选择记录位";
                    _description.text = "空位直接开始；已有记录需要再确认一次才会覆盖。";
                    break;
                case SaveSlotAction.LoadGame:
                    _heading.text = "读取记录";
                    _description.text = "读取角色、经验与故事标记；不会回到某一句对白。";
                    break;
                default:
                    _heading.text = "保存游戏";
                    _description.text = "写入当前角色与故事状态；已有记录需要确认覆盖。";
                    break;
            }

            RefreshRows();
            _status.text = "记录文案为界面占位稿；存档内容由角色与故事模型校验。";
        }

        public void Close()
        {
            Hide();
            Action cancelled = Cancelled;
            if (cancelled != null) cancelled.Invoke();
        }

        /// <summary>Hides the page without firing <see cref="Cancelled"/>, for scene changes.</summary>
        public void Hide()
        {
            _root.SetActive(false);
            _awaitingConfirmation = false;
            _confirmation.SetActive(false);
        }

        public void Select(int slot)
        {
            int index = GameSaveCatalog.ClampSlot(slot);
            _selectedSlot = index;
            GameSaveSummary summary = Find(index);
            bool occupied = summary != null && summary.Exists;
            bool readable = summary != null && summary.Readable;

            if (_action == SaveSlotAction.LoadGame && (!occupied || !readable))
            {
                _status.text = "这个记录位为空或无法读取，请选择另一条记录。";
                _awaitingConfirmation = false;
                _confirmation.SetActive(false);
                return;
            }

            bool needsConfirmation = occupied && _action != SaveSlotAction.LoadGame;
            if (needsConfirmation)
            {
                _awaitingConfirmation = true;
                _confirmation.SetActive(true);
                _confirmLabel.text = "记录 " + index.ToString("00") + " 已有内容，确认" +
                    (_action == SaveSlotAction.NewGame ? "开始新游戏并覆盖" : "保存并覆盖") + "？";
                _status.text = "覆盖不会改变旧存档之外的设置；取消后不会写入任何文件。";
                return;
            }

            FireConfirmed(index);
        }

        public void ConfirmSelection()
        {
            if (!_awaitingConfirmation || _selectedSlot <= 0) return;
            FireConfirmed(_selectedSlot);
        }

        public void CancelSelection()
        {
            _awaitingConfirmation = false;
            _confirmation.SetActive(false);
            _status.text = "已取消；没有写入记录。";
        }

        private void FireConfirmed(int slot)
        {
            _awaitingConfirmation = false;
            _confirmation.SetActive(false);
            Action<int, SaveSlotAction> confirmed = Confirmed;
            if (confirmed != null) confirmed.Invoke(slot, _action);
        }

        private void RefreshRows()
        {
            for (int i = 0; i < _slotButtons.Length; i++)
            {
                int slot = i + 1;
                GameSaveSummary summary = Find(slot);
                bool occupied = summary != null && summary.Exists;
                bool readable = summary != null && summary.Readable;
                string first = "记录 " + slot.ToString("00") + "   ·   " + (occupied ? summary.ChapterLabel : "空记录位");
                string second = occupied ? "\n" + summary.TimeLabel + "   ·   " + summary.DetailLabel : "\n尚无可读取的记录";
                _slotLabels[i].text = first + second;
                _slotButtons[i].interactable = _action != SaveSlotAction.LoadGame || (occupied && readable);
            }
        }

        private GameSaveSummary Find(int slot)
        {
            for (int i = 0; i < _summaries.Length; i++)
            {
                if (_summaries[i] != null && _summaries[i].SlotIndex == slot) return _summaries[i];
            }
            return null;
        }
    }
}
