using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using PostSchool.Dialogue;
using PostSchool.Prototype;
using PostSchool.Ui;
using PostSchool.Ui.Menu;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PostSchool.VisualCapture
{
    /// <summary>
    /// Runs only in a Windows Player launched with <c>-ps-capture-dir</c>. It drives the real front end,
    /// the real paper sheet, the real Q dialogue and the real pause menu, and writes actual Player
    /// screenshots with ScreenCapture. It is not a Game View screenshot, a Scene View render, an
    /// offline proof image, or a stand-in for the geometry gates.
    ///
    /// Continuous frames are captured during the authored opening animation. A manifest records the
    /// Unity version, the resolution and every file, so CI can prove which real frames arrived.
    /// </summary>
    public sealed class VisualCaptureDriver : MonoBehaviour
    {
        private const string DirectoryArg = "-ps-capture-dir";
        private const string LabelArg = "-ps-capture-label";
        private const string WidthArg = "-ps-capture-width";
        private const string HeightArg = "-ps-capture-height";

        [Serializable]
        private sealed class CaptureRecord
        {
            public string file;
            public string scene;
            public string stage;
            public int width;
            public int height;
            public string unityVersion;
            public string capturedAtUtc;
        }

        [Serializable]
        private sealed class CaptureManifest
        {
            public string source = "Windows Standalone Player / ScreenCapture.CaptureScreenshot";
            public string unityVersion;
            public string label;
            public int width;
            public int height;
            public List<CaptureRecord> frames = new List<CaptureRecord>();
        }

        private string _directory;
        private string _label;
        private int _requestedWidth;
        private int _requestedHeight;
        private bool _failed;
        private readonly List<CaptureRecord> _frames = new List<CaptureRecord>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            string[] args = Environment.GetCommandLineArgs();
            string directory = ValueAfter(args, DirectoryArg);
            if (string.IsNullOrWhiteSpace(directory)) return;
            if (FindObjectOfType<VisualCaptureDriver>() != null) return;

            GameObject host = new GameObject("Visual Capture Driver");
            DontDestroyOnLoad(host);
            VisualCaptureDriver driver = host.AddComponent<VisualCaptureDriver>();
            driver.Configure(
                directory,
                ValueAfter(args, LabelArg) ?? "capture",
                ParseInt(ValueAfter(args, WidthArg)),
                ParseInt(ValueAfter(args, HeightArg)));
        }

        private void Configure(string directory, string label, int width, int height)
        {
            _directory = Path.GetFullPath(directory);
            _label = string.IsNullOrWhiteSpace(label) ? "capture" : label;
            _requestedWidth = width;
            _requestedHeight = height;
            Directory.CreateDirectory(_directory);
        }

        private void Start()
        {
            if (string.IsNullOrEmpty(_directory)) return;
            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            if (_requestedWidth > 0 && _requestedHeight > 0)
            {
                Screen.SetResolution(_requestedWidth, _requestedHeight, false);
                for (int i = 0; i < 4; i++) yield return new WaitForEndOfFrame();
            }

            float deadline = Time.realtimeSinceStartup + 240f;
            yield return CaptureWhen(() => FrontEndShell.Instance != null
                && FrontEndShell.Instance.IsBootComplete
                && FrontEndShell.Instance.IsMainMenuVisible, "main_menu", deadline);
            yield return Settle(0.35f);

            if (!TryClick("Main Menu/Menu Column/Settings", "settings")) yield break;
            yield return Settle(0.30f);
            yield return Capture("settings");
            if (!TryClick("Back", "settings back")) yield break;
            yield return null;

            if (!TryClick("Main Menu/Menu Column/Records", "records")) yield break;
            yield return Settle(0.30f);
            yield return Capture("records");
            if (!TryClick("Close Records", "records close")) yield break;
            yield return null;

            if (!TryClick("Main Menu/Menu Column/New Game", "new game")) yield break;
            yield return null;
            if (!TryClick("Slot 01", "record slot 01")) yield break;

            yield return CaptureWhen(() => SceneManager.GetActiveScene().name == FrontEndShell.GameSceneName
                && FindObjectOfType<PrototypeSceneBootstrap>() != null
                && FindObjectOfType<CharacterSheetView>() != null
                && FindObjectOfType<CharacterSheetView>().IsVisible,
                "character_sheet", Time.realtimeSinceStartup + 25f);
            yield return Settle(0.30f);

            for (int i = 0; i < 4; i++)
            {
                if (!TryClick("Allocate Physique", "allocate physique " + i)) yield break;
                yield return null;
            }
            for (int i = 0; i < 3; i++)
            {
                if (!TryClick("Allocate Psyche", "allocate psyche " + i)) yield break;
                yield return null;
            }
            yield return Settle(0.20f);
            yield return Capture("character_sheet_allocated");
            if (!TryClick("Confirm Sheet", "confirm sheet")) yield break;

            // Six real frames of the authored wake-up / teacher-entry animation.
            int openingFrame = 0;
            float nextOpeningFrame = Time.realtimeSinceStartup + 0.45f;
            while (openingFrame < 6 && Time.realtimeSinceStartup < deadline)
            {
                if (Time.realtimeSinceStartup >= nextOpeningFrame)
                {
                    yield return Capture("opening_" + openingFrame.ToString("00"));
                    openingFrame++;
                    nextOpeningFrame = Time.realtimeSinceStartup + 0.65f;
                }
                yield return null;
            }

            DialoguePresenter presenter = FindObjectOfType<DialoguePresenter>();
            yield return CaptureWhen(() => presenter != null && presenter.IsActive,
                "q_dialogue", Time.realtimeSinceStartup + 50f);
            yield return Settle(0.20f);

            bool capturedChoice = false;
            PrototypeSceneBootstrap bootstrap = FindObjectOfType<PrototypeSceneBootstrap>();
            int guard = 0;
            while (bootstrap != null && !bootstrap.OpeningFinished && guard++ < 120)
            {
                if (presenter.IsAwaitingChoice)
                {
                    if (!capturedChoice)
                    {
                        yield return Capture("q_dialogue_choice");
                        capturedChoice = true;
                    }
                    presenter.Choose(0);
                }
                else
                {
                    presenter.AdvanceOrClose();
                }
                yield return null;
            }

            if (bootstrap == null || !bootstrap.OpeningFinished)
            {
                Fail("Q prologue did not reach its authored hand-off within the capture budget.");
                yield break;
            }

            // The prologue immediately hands over to the imagination scene, which starts with nine
            // authored line nodes before its first choice. The real advance button has to be pressed
            // through those lines; waiting for IsAwaitingChoice without advancing times out. Capture
            // the choice, take its attribute-checked answer, then leave the scene.
            yield return AdvanceToChoice(presenter, "imagination_choice",
                Time.realtimeSinceStartup + 20f);
            if (_failed) yield break;
            int checkedIndex = CheckedChoiceIndex(presenter);
            if (checkedIndex < 0)
            {
                Fail("The imagination choice node has no attribute-checked answer.");
                yield break;
            }
            presenter.Choose(checkedIndex);
            yield return Settle(0.25f);
            yield return Capture("imagination_check");

            guard = 0;
            while (presenter.IsActive && guard++ < 120)
            {
                if (presenter.IsAwaitingChoice)
                {
                    int count = ChoiceCount(presenter);
                    presenter.Choose(count > 0 ? Mathf.Min(3, count - 1) : 0);
                }
                else
                {
                    presenter.AdvanceOrClose();
                }
                yield return null;
            }
            yield return Settle(0.40f);
            yield return Capture("classroom_exploration");

            FrontEndShell shell = FrontEndShell.Instance;
            if (shell == null)
            {
                Fail("The persistent front-end shell was lost before the pause capture.");
                yield break;
            }
            shell.SendMessage("OpenPauseMenu", SendMessageOptions.DontRequireReceiver);
            yield return CaptureWhen(() => shell.IsPauseMenuVisible, "pause_menu",
                Time.realtimeSinceStartup + 8f);
            shell.SendMessage("ResumeGame", SendMessageOptions.DontRequireReceiver);
            yield return Settle(0.20f);

            WriteManifest();
            Debug.Log($"Visual capture {_label}: {_frames.Count} real Player frames at "
                + $"{Screen.width}x{Screen.height}; failed={_failed}");
            Application.Quit(_failed ? 1 : 0);
        }

        private IEnumerator CaptureWhen(Func<bool> condition, string stage, float deadline)
        {
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            if (!condition())
            {
                Fail("Timed out waiting for '" + stage + "'.");
                yield break;
            }
            yield return Capture(stage);
        }

        /// <summary>
        /// Presses the real dialogue advance button until the authored script reaches a choice. A
        /// CaptureWhen on IsAwaitingChoice alone is wrong for scripts that open with line nodes: the
        /// fourth CI run reached the imagination hand-off but then waited on n_q_1 forever.
        /// </summary>
        private IEnumerator AdvanceToChoice(DialoguePresenter presenter, string stage, float deadline)
        {
            while (presenter != null && presenter.IsActive && !presenter.IsAwaitingChoice
                && Time.realtimeSinceStartup < deadline)
            {
                presenter.AdvanceOrClose();
                yield return null;
            }

            if (presenter == null || !presenter.IsActive || !presenter.IsAwaitingChoice)
            {
                Fail("Timed out waiting for '" + stage + "'.");
                yield break;
            }

            yield return Capture(stage);
        }

        private IEnumerator Capture(string stage)
        {
            string fileName = stage + "_" + _label + ".png";
            string path = Path.Combine(_directory, fileName);
            if (File.Exists(path)) File.Delete(path);

            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(path, 1);

            float deadline = Time.realtimeSinceStartup + 6f;
            while ((!File.Exists(path) || new FileInfo(path).Length < 2048L)
                && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            if (!File.Exists(path) || new FileInfo(path).Length < 2048L)
            {
                Fail("ScreenCapture did not write a usable PNG for '" + stage + "'.");
                yield break;
            }

            _frames.Add(new CaptureRecord
            {
                file = fileName,
                scene = SceneManager.GetActiveScene().name,
                stage = stage,
                width = Screen.width,
                height = Screen.height,
                unityVersion = Application.unityVersion,
                capturedAtUtc = DateTime.UtcNow.ToString("o"),
            });
        }

        private IEnumerator Settle(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        private bool TryClick(string path, string stage)
        {
            GameObject gameObject = GameObject.Find(path);
            Button button = gameObject != null ? gameObject.GetComponent<Button>() : null;
            if (button == null)
            {
                Fail("Active UI button '" + path + "' was not found for '" + stage + "'.");
                return false;
            }
            button.onClick.Invoke();
            return true;
        }

        private static DialogueChoice[] CurrentChoices(DialoguePresenter presenter)
        {
            FieldInfo runnerField = typeof(DialoguePresenter).GetField("_runner",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (runnerField == null) return null;
            object runner = runnerField.GetValue(presenter);
            if (runner == null) return null;

            PropertyInfo currentProperty = runner.GetType().GetProperty("Current",
                BindingFlags.Instance | BindingFlags.Public);
            object node = currentProperty != null ? currentProperty.GetValue(runner) : null;
            if (node == null) return null;

            FieldInfo choicesField = node.GetType().GetField("choices",
                BindingFlags.Instance | BindingFlags.Public);
            return choicesField != null ? choicesField.GetValue(node) as DialogueChoice[] : null;
        }

        private static int CheckedChoiceIndex(DialoguePresenter presenter)
        {
            DialogueChoice[] choices = CurrentChoices(presenter);
            if (choices == null) return -1;
            return Array.FindIndex(choices, c => !string.IsNullOrEmpty(c.checkAttribute));
        }

        private static int ChoiceCount(DialoguePresenter presenter)
        {
            DialogueChoice[] choices = CurrentChoices(presenter);
            return choices == null ? 0 : choices.Length;
        }

        private void WriteManifest()
        {
            CaptureManifest manifest = new CaptureManifest
            {
                unityVersion = Application.unityVersion,
                label = _label,
                width = Screen.width,
                height = Screen.height,
                frames = new List<CaptureRecord>(_frames),
            };
            string path = Path.Combine(_directory, "capture_manifest_" + _label + ".json");
            // Encoding.UTF8 emits a BOM on Windows; the offline gate reads strict UTF-8 JSON.
            File.WriteAllText(path, JsonUtility.ToJson(manifest, true), new System.Text.UTF8Encoding(false));
        }

        private void Fail(string message)
        {
            _failed = true;
            Debug.LogError("Visual capture " + _label + ": " + message);
            WriteManifest();
            Application.Quit(1);
        }

        private void OnApplicationQuit()
        {
            if (!_failed || _frames.Count == 0) return;
            WriteManifest();
        }

        private static string ValueAfter(string[] args, string flag)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            }
            return null;
        }

        private static int ParseInt(string value)
        {
            return int.TryParse(value, out int result) ? result : 0;
        }
    }
}
