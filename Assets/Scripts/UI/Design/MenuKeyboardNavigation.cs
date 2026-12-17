using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PostSchool.Ui.Design
{
    /// <summary>
    /// Explicit arrow-key order for the three-item title screen. The Input System's UI module also has
    /// a move action, so menu buttons are switched to Navigation.Mode.None: this component is then the
    /// single owner of up/down order. Enter/Space are deliberately NOT handled here: the EventSystem's
    /// Submit action already calls the selected real uGUI Button's onClick, and handling them twice
    /// would open a sub-page twice. Hovering with the pointer still moves the EventSystem selection,
    /// which SyncFromEventSystem picks up on the next frame.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class MenuKeyboardNavigation : MonoBehaviour
    {
        private readonly List<Button> _buttons = new List<Button>();
        private int _index;

        public void Configure(IEnumerable<Button> buttons)
        {
            _buttons.Clear();
            if (buttons != null) _buttons.AddRange(buttons);
            _index = 0;
            SelectCurrent();
        }

        private void OnEnable()
        {
            SelectCurrent();
        }

        private void Update()
        {
            if (_buttons.Count == 0) return;
            SyncFromEventSystem();

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame) Move(-1);
            else if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame) Move(1);
            // Enter / Space are the EventSystem's Submit action. Calling onClick here as well would
            // invoke the same real Button twice in one frame.
        }

        private void SyncFromEventSystem()
        {
            if (EventSystem.current == null) return;
            GameObject selected = EventSystem.current.currentSelectedGameObject;
            if (selected == null) return;
            for (int i = 0; i < _buttons.Count; i++)
            {
                if (_buttons[i] != null && _buttons[i].gameObject == selected)
                {
                    _index = i;
                    return;
                }
            }
        }

        private void Move(int delta)
        {
            int start = _index;
            for (int step = 0; step < _buttons.Count; step++)
            {
                _index = (_index + delta + _buttons.Count) % _buttons.Count;
                if (_buttons[_index] != null && _buttons[_index].interactable) break;
            }

            if (_index == start && (_buttons[_index] == null || !_buttons[_index].interactable)) return;
            SelectCurrent();
        }

        private void SelectCurrent()
        {
            if (_buttons.Count == 0 || _index < 0 || _index >= _buttons.Count) return;
            Button button = _buttons[_index];
            if (button == null || !button.interactable) return;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(button.gameObject);
            button.Select();
        }
    }
}
