using PostSchool.Ui.Design;
using UnityEngine;
using UnityEngine.UI;

namespace PostSchool.Ui.Menu
{
    /// <summary>
    /// The boot and scene-transition page: an original painted classroom ground, a chalk progress
    /// rule and a rotating set of production notes. It reads like a lesson register rather than a
    /// spinning logo; all copy here is interface placeholder text, not authored narrative.
    /// </summary>
    public sealed class LoadingScreenView
    {
        private static readonly string[] Hints =
        {
            "【界面占位】记录只保存角色、经验与故事标记，不回到某一句对白。",
            "【界面占位】A− / A+ 可以调整对白字号；设置会记住你的选择。",
            "【界面占位】Esc 打开暂停页；保存与读取都使用三个记录位。",
            "【界面占位】固定机位只是观察教室的另一种方式，可以随时关掉。",
        };

        private readonly GameObject _root;
        private readonly RawImage _backdrop;
        private readonly Text _title;
        private readonly Text _stage;
        private readonly Text _counter;
        private readonly Text _hint;
        private readonly Text _percentage;
        private readonly Image _fill;
        private int _step;
        private int _stepCount = 4;

        public LoadingScreenView(Transform canvas, Texture backdrop)
        {
            _root = MenuWidgets.Panel(canvas, "Loading Page", Vector2.zero, Vector2.one,
                MenuPalette.Backdrop, raycastTarget: true).gameObject;
            _backdrop = MenuWidgets.Backdrop(_root.transform, "Painted Classroom", backdrop);
            MenuWidgets.Panel(_root.transform, "Ink Wash", Vector2.zero, Vector2.one,
                MenuPalette.WithAlpha(MenuPalette.Backdrop, 0.54f));
            DesignWidgets.AddMotion(_root);
            DesignWidgets.AddFrame(_root.transform,
                VisualIdentity.WithAlpha(VisualIdentity.Ochre, 0.22f), 0.0025f);

            // A torn-paper vertical strip on the left, with a chalk rule under the title.
            Image strip = MenuWidgets.Panel(_root.transform, "Register Strip",
                new Vector2(0.045f, 0.08f), new Vector2(0.46f, 0.92f),
                MenuPalette.WithAlpha(MenuPalette.PaperShade, 0.94f));
            MenuWidgets.Rule(strip.transform, "Oxblood Edge", new Vector2(0f, 0f), new Vector2(0.018f, 1f), MenuPalette.Oxblood);
            MenuWidgets.Rule(strip.transform, "Ochre Rule", new Vector2(0.09f, 0.78f), new Vector2(0.92f, 0.787f), MenuPalette.Ochre);
            DesignWidgets.AddFrame(strip.transform,
                VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.72f), 0.006f);

            _title = MenuWidgets.Label(strip.transform, "Game Title",
                new Vector2(0.09f, 0.80f), new Vector2(0.94f, 0.96f),
                "POST SCHOOL", 58, MenuPalette.Ink, TextAnchor.MiddleLeft, serif: true);
            MenuWidgets.Label(strip.transform, "Subtitle",
                new Vector2(0.09f, 0.70f), new Vector2(0.94f, 0.79f),
                "放学以后 · 第一页", 24, MenuPalette.MutedInk, TextAnchor.MiddleLeft, serif: true);
            _stage = MenuWidgets.Label(strip.transform, "Loading Stage",
                new Vector2(0.09f, 0.55f), new Vector2(0.94f, 0.66f),
                "正在整理课桌……", 28, MenuPalette.Ink);
            _counter = MenuWidgets.Label(strip.transform, "Step Counter",
                new Vector2(0.09f, 0.46f), new Vector2(0.94f, 0.54f),
                "01 / 04", 19, MenuPalette.Ochre);

            Image track = MenuWidgets.ProgressBar(strip.transform, "Progress Track",
                new Vector2(0.09f, 0.39f), new Vector2(0.91f, 0.405f), out _fill);
            _percentage = MenuWidgets.Label(strip.transform, "Progress Percent",
                new Vector2(0.09f, 0.31f), new Vector2(0.91f, 0.38f),
                "0%", 18, MenuPalette.MutedInk, TextAnchor.MiddleRight);
            MenuWidgets.Rule(strip.transform, "Lower Rule", new Vector2(0.09f, 0.27f), new Vector2(0.91f, 0.273f), MenuPalette.Rule);
            _hint = MenuWidgets.Label(strip.transform, "Loading Note",
                new Vector2(0.09f, 0.08f), new Vector2(0.91f, 0.25f),
                Hints[0], 19, MenuPalette.MutedInk, TextAnchor.UpperLeft);

            MenuWidgets.Label(_root.transform, "Draft Notice",
                new Vector2(0.52f, 0.045f), new Vector2(0.955f, 0.09f),
                "界面文案为占位稿 · 待作者审定", 16, MenuPalette.DimInk, TextAnchor.MiddleRight);
        }

        public bool IsVisible => _root != null && _root.activeSelf;

        public void SetBackdrop(Texture texture)
        {
            if (_backdrop != null) _backdrop.texture = texture;
        }

        public void Show(string stage, int steps)
        {
            _root.SetActive(true);
            _stepCount = Mathf.Max(1, steps);
            _step = 0;
            SetStage(stage);
            SetProgress(0f);
            SetHint(0);
        }

        public void Hide()
        {
            _root.SetActive(false);
        }

        public void SetStage(string stage)
        {
            if (_stage != null) _stage.text = stage ?? string.Empty;
        }

        public void NextStage(string stage)
        {
            _step = Mathf.Min(_stepCount, _step + 1);
            if (_counter != null) _counter.text = _step.ToString("00") + " / " + _stepCount.ToString("00");
            SetStage(stage);
            SetHint(_step);
            SetProgress((float)_step / _stepCount);
        }

        public void SetProgress(float progress)
        {
            MenuWidgets.SetProgress(_fill, progress);
            if (_percentage != null) _percentage.text = Mathf.RoundToInt(Mathf.Clamp01(progress) * 100f) + "%";
        }

        public void SetHintsVisible(bool visible)
        {
            if (_hint != null) _hint.gameObject.SetActive(visible);
        }

        private void SetHint(int index)
        {
            if (_hint == null) return;
            _hint.text = Hints[Mathf.Abs(index) % Hints.Length];
        }
    }
}
