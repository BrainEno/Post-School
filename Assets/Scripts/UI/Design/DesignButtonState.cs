using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PostSchool.Ui.Design
{
    /// <summary>
    /// One state language for every button made by the three legacy factories. Unity's ColorTint still
    /// owns the face colour; this component owns the focus mark and the label ink, and explicitly
    /// supports pointer, keyboard selection, press and disabled states. It does not own navigation or
    /// click behaviour, so a button stays a real uGUI Button for mouse, keyboard and tests.
    /// </summary>
    public sealed class DesignButtonState : MonoBehaviour,
        IPointerEnterHandler,
        IPointerExitHandler,
        ISelectHandler,
        IDeselectHandler,
        IPointerDownHandler,
        IPointerUpHandler
    {
        private Button _button;
        private Graphic _label;
        private Graphic _focusMark;
        private Color _normalInk;
        private bool _hover;
        private bool _selected;
        private bool _pressed;
        private bool _lastInteractable;

        public void Configure(Button button, Graphic label, Graphic focusMark, Color normalInk)
        {
            _button = button;
            _label = label;
            _focusMark = focusMark;
            _normalInk = normalInk;
            _lastInteractable = button == null || button.interactable;
            Refresh();
        }

        private void OnEnable()
        {
            Refresh();
        }

        private void Update()
        {
            if (_button == null) return;
            bool interactable = _button.interactable;
            if (interactable == _lastInteractable) return;
            _lastInteractable = interactable;
            if (!interactable)
            {
                _hover = false;
                _selected = false;
                _pressed = false;
            }

            Refresh();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hover = true;
            if (_button != null && _button.interactable && EventSystem.current != null
                && EventSystem.current.currentSelectedGameObject != gameObject)
            {
                EventSystem.current.SetSelectedGameObject(gameObject);
            }

            Refresh();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hover = false;
            Refresh();
        }

        public void OnSelect(BaseEventData eventData)
        {
            _selected = true;
            Refresh();
        }

        public void OnDeselect(BaseEventData eventData)
        {
            _selected = false;
            Refresh();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _pressed = true;
            Refresh();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _pressed = false;
            Refresh();
        }

        private void Refresh()
        {
            if (_button == null) return;
            bool interactable = _button.interactable;
            bool active = interactable && (_hover || _selected || _pressed);

            if (_focusMark != null) _focusMark.enabled = active;
            if (_label == null) return;

            if (!interactable) _label.color = VisualIdentity.DisabledInk;
            else if (_pressed) _label.color = VisualIdentity.PressedInk;
            else if (active) _label.color = VisualIdentity.FocusInk;
            else _label.color = _normalInk;
        }
    }
}
