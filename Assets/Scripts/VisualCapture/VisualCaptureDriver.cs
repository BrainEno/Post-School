using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using PostSchool.Character;
using PostSchool.Core;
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

        /// <summary>
        /// One pass/fail verdict on a checked frame, written into the manifest so the offline gate and
        /// the CI annotations can both read the numbers. The acceptance rule this encodes: a captured
        /// frame must not be a UI panel floating on pure black, and the character the frame is about
        /// must actually be inside the picture.
        /// </summary>
        [Serializable]
        private sealed class FrameCheck
        {
            public string stage;
            public string name;
            public string actual;
            public string limit;
            public bool passed;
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
            public List<FrameCheck> checks = new List<FrameCheck>();
            public List<string> diagnostics = new List<string>();
        }

        private string _directory;
        private string _label;
        private int _requestedWidth;
        private int _requestedHeight;
        private bool _failed;
        private readonly List<CaptureRecord> _frames = new List<CaptureRecord>();
        private readonly List<FrameCheck> _checks = new List<FrameCheck>();
        private readonly List<string> _diagnostics = new List<string>();

        /// <summary>The pixels of the most recent pixel-enabled capture, kept for the frame check.</summary>
        private Texture2D _lastFrame;
        private string _lastFrameStage;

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

            // Six real frames of the authored wake-up / teacher-entry animation. Pixels are kept for
            // the last one: it is the 开场醒来后 frame the acceptance check measures.
            int openingFrame = 0;
            string lastWakeStage = null;
            float nextOpeningFrame = Time.realtimeSinceStartup + 0.45f;
            while (openingFrame < 6 && Time.realtimeSinceStartup < deadline)
            {
                if (Time.realtimeSinceStartup >= nextOpeningFrame)
                {
                    lastWakeStage = "opening_" + openingFrame.ToString("00");
                    yield return Capture(lastWakeStage, true);
                    openingFrame++;
                    nextOpeningFrame = Time.realtimeSinceStartup + 0.65f;
                }
                yield return null;
            }

            DialoguePresenter presenter = FindObjectOfType<DialoguePresenter>();

            // 开场醒来后: the wake camera must be inside the room, showing the protagonist, on a
            // frame that is not大面积纯黑.
            if (lastWakeStage != null)
            {
                yield return CheckFrame(lastWakeStage, "Skinned Protagonist",
                    new Rect(0.10f, 0.30f, 0.70f, 0.62f), false, 0.005f, 0.10f);
            }

            yield return CaptureWhen(() => presenter != null && presenter.IsActive,
                "q_dialogue", Time.realtimeSinceStartup + 50f, true);
            yield return Settle(0.20f);

            // 与Q对话期: the portrait must be framing Q, his head at the layout's 340 px @ 1080
            // promise, on a frame that is not大面积纯黑.
            yield return CheckFrame("q_dialogue", "Skinned Q",
                new Rect(0.05f, 0.32f, 0.39f, 0.60f), true, 0.05f, 0f);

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
            yield return Capture("classroom_exploration", true);

            // 自由行走初始位: the follow camera must be back inside the room behind the protagonist,
            // showing him and the room's depth, on a frame that is not大面积纯黑.
            yield return CheckFrame("classroom_exploration", "Skinned Protagonist",
                new Rect(0.03f, 0.22f, 0.75f, 0.70f), false, 0.005f, 0.15f);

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

            // Frame-check failures do not abort the run — every stage still gets its frame and its
            // numbers into the manifest — but they do fail the Player, so the capture job goes red
            // and CI carries the numbers up as annotations.
            bool checksFailed = false;
            foreach (FrameCheck check in _checks)
            {
                if (check.passed) continue;
                checksFailed = true;
                Debug.LogError($"Visual capture frame check FAILED [{_label}/{check.stage}] "
                    + $"{check.name}: {check.actual} (limit {check.limit})");
            }

            if (checksFailed)
            {
                foreach (string diagnostic in _diagnostics)
                {
                    Debug.LogError("Visual capture frame diagnostic " + diagnostic);
                }
                _failed = true;
            }

            WriteManifest();
            Debug.Log($"Visual capture {_label}: {_frames.Count} real Player frames at "
                + $"{Screen.width}x{Screen.height}; checks={_checks.Count}, failed={_failed}");
            Application.Quit(_failed ? 1 : 0);
        }

        private IEnumerator CaptureWhen(Func<bool> condition, string stage, float deadline)
        {
            yield return CaptureWhen(condition, stage, deadline, false);
        }

        private IEnumerator CaptureWhen(Func<bool> condition, string stage, float deadline, bool withPixels)
        {
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            if (!condition())
            {
                Fail("Timed out waiting for '" + stage + "'.");
                yield break;
            }
            yield return Capture(stage, withPixels);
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
            yield return Capture(stage, false);
        }

        /// <summary>
        /// Writes the frame's PNG and, for the checked stages, keeps the same frame's pixels in
        /// <see cref="_lastFrame"/> so <see cref="CheckFrame"/> can measure them. One readback, one
        /// frame: the texture is grabbed after WaitForEndOfFrame so it is the very picture that was
        /// written, not the next one.
        /// </summary>
        private IEnumerator Capture(string stage, bool withPixels)
        {
            string fileName = stage + "_" + _label + ".png";
            string path = Path.Combine(_directory, fileName);
            if (File.Exists(path)) File.Delete(path);

            yield return new WaitForEndOfFrame();

            if (withPixels)
            {
                if (_lastFrame != null) UnityEngine.Object.Destroy(_lastFrame);
                _lastFrame = ScreenCapture.CaptureScreenshotAsTexture();
                _lastFrameStage = stage;
            }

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

        // ------------------------------------------------- three-frame acceptance checks

        /// <summary>
        /// The owner's acceptance rule for real frames, measured instead of eyeballed: the non-UI area
        /// of the frame must not be大面积纯黑, and the character the frame is about must be inside the
        /// picture, lit, and big enough to read. Every number lands in the manifest; a failure makes
        /// the Player exit non-zero so the capture job goes red, and CI surfaces the numbers as
        /// annotations. Stages: 开场醒来后 (last opening frame), 与Q对话期 (q_dialogue), 自由行走初始位
        /// (classroom_exploration).
        /// </summary>
        private IEnumerator CheckFrame(string stage, string subjectRootName, Rect sample, bool dialoguePortrait,
            float minCoverage, float minHeightFraction)
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                AddCheck(stage, "camera present", "Camera.main is null", "a main camera", false);
                yield break;
            }

            if (_lastFrame == null || _lastFrameStage != stage)
            {
                AddCheck(stage, "frame pixels captured", _lastFrameStage ?? "none", "pixels for " + stage, false);
                yield break;
            }

            GameObject subject = GameObject.Find(subjectRootName);
            SkinnedMeshRenderer renderer = subject != null ? subject.GetComponentInChildren<SkinnedMeshRenderer>() : null;

            // --- diagnostics: one line per stage, the numbers the failure messages are made of.
            StringBuilder diag = new StringBuilder();
            diag.Append("stage=").Append(stage);
            diag.Append(" cam=(").Append(camera.transform.position.x.ToString("0.00")).Append(", ")
                .Append(camera.transform.position.y.ToString("0.00")).Append(", ")
                .Append(camera.transform.position.z.ToString("0.00")).Append(")")
                .Append(" euler=(").Append(camera.transform.eulerAngles.x.ToString("0.0")).Append(", ")
                .Append(camera.transform.eulerAngles.y.ToString("0.0")).Append(", ")
                .Append(camera.transform.eulerAngles.z.ToString("0.0")).Append(")")
                .Append(" fov=").Append(camera.fieldOfView.ToString("0.0"));
            diag.Append(" rayCenter='").Append(RayHitName(camera, new Vector3(0.5f, 0.5f, 0f))).Append('\'');
            diag.Append(" rayLeft='").Append(RayHitName(camera, new Vector3(0.26f, 0.5f, 0f))).Append('\'');

            // --- 1. the non-UI sample must not be大面积纯黑.
            float nearBlack = SampleFraction(_lastFrame, sample, false, out float bright, out int sampled);
            bool pixelsOk = nearBlack < 0.40f;
            AddCheck(stage, "non-UI sample is not大面积纯黑",
                $"{nearBlack:P1} near-black / {bright:P1} lit of {sampled} px in ({sample.xMin:0.00},{sample.yMin:0.00})-({sample.xMax:0.00},{sample.yMax:0.00})",
                "near-black < 40%", pixelsOk);
            diag.Append(" nearBlack=").Append(nearBlack.ToString("P1"))
                .Append(" bright=").Append(bright.ToString("P1"))
                .Append(" samplePx=").Append(sampled);

            if (renderer == null)
            {
                AddCheck(stage, "character present", subjectRootName + " not found", "renderer found and enabled", false);
                diag.Append(" subject='").Append(subjectRootName).Append("' MISSING");
                _diagnostics.Add(diag.ToString());
                Debug.Log("Visual capture frame check " + diag);
                yield break;
            }

            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy)
            {
                AddCheck(stage, "character renderer enabled", subjectRootName + " disabled", "renderer enabled", false);
            }

            diag.Append(" subject='").Append(subjectRootName).Append("' bounds=").Append(renderer.bounds);

            // Whose light is even in the room: the capture run measured figures at luma 14-24 while
            // walls read 74+, and two added fills moved the number by one. The inventory says
            // whether the rig created them, whether they are on, and what the sun is set to.
            diag.Append(" lights=");
            foreach (Light light in UnityEngine.Object.FindObjectsOfType<Light>())
            {
                diag.Append('[').Append(light.name).Append(' ').Append(light.type)
                    .Append(" i=").Append(light.intensity)
                    .Append(light.enabled ? string.Empty : " OFF")
                    .Append(light.gameObject.activeInHierarchy ? string.Empty : " INACTIVE")
                    .Append(']');
            }
            diag.Append(" sun=").Append(RenderSettings.sun != null
                ? RenderSettings.sun.name + " i=" + RenderSettings.sun.intensity
                : "none");
            diag.Append(" mat=").Append(renderer.sharedMaterial != null
                ? renderer.sharedMaterial.name + "/" + renderer.sharedMaterial.shader.name
                    + " base=" + renderer.sharedMaterial.GetColor("_BaseColor")
                : "none");

            // --- 2. the character must land inside the frame. The portrait is built around the HEAD
            // (a correct close-up crops the legs, so a full-body rectangle centre would fall below
            // the frame by design); body frames measure the rectangle centre. The portrait's x is
            // also held clear of the dialogue column at screen x 0.515 — a face under the panel is
            // the defect this whole check exists to catch. The rectangle itself comes from the bones
            // (see CharacterScreenRect), not from renderer.bounds.
            Transform headBone = FindBone(renderer, "Head");
            bool projected;
            Rect screenRect = CharacterScreenRect(renderer, camera, headBone, out projected);
            Vector3 centerScreen = dialoguePortrait && headBone != null
                ? camera.WorldToScreenPoint(headBone.position)
                : new Vector3(
                    (screenRect.xMin + screenRect.xMax) * 0.5f * Screen.width,
                    (screenRect.yMin + screenRect.yMax) * 0.5f * Screen.height,
                    1f);
            float xMaxCentre = dialoguePortrait ? 0.48f : 0.95f;
            bool centerInFrame = projected && (dialoguePortrait ? centerScreen.z > 0f : true)
                && centerScreen.x > Screen.width * 0.05f && centerScreen.x < Screen.width * xMaxCentre
                && centerScreen.y > Screen.height * 0.05f && centerScreen.y < Screen.height * 0.95f;
            AddCheck(stage, dialoguePortrait ? "Q head centre inside frame, clear of the dialogue column" : "character rectangle centre inside frame",
                projected
                    ? $"centre=({centerScreen.x / Screen.width:0.00},{centerScreen.y / Screen.height:0.00}) rect=({screenRect.xMin:0.00},{screenRect.yMin:0.00})-({screenRect.xMax:0.00},{screenRect.yMax:0.00})"
                    : "character points project behind the camera",
                dialoguePortrait ? "centre in (0.05,0.48) x (0.05,0.95)" : "centre in (0.05,0.95)^2",
                centerInFrame);
            diag.Append(" screenRect=(").Append(screenRect.xMin.ToString("0.00")).Append(',')
                .Append(screenRect.yMin.ToString("0.00")).Append(")-(")
                .Append(screenRect.xMax.ToString("0.00")).Append(',')
                .Append(screenRect.yMax.ToString("0.00")).Append(')');

            // --- 3. the character must occupy a visible share of the screen.
            float coverage = projected ? IntersectionArea(screenRect, new Rect(0f, 0f, 1f, 1f)) : 0f;
            AddCheck(stage, "character coverage of frame",
                $"{coverage:P1} of the screen", $">= {minCoverage:P0}", coverage >= minCoverage);
            diag.Append(" coverage=").Append(coverage.ToString("P1"));

            // --- 4. the figure's OWN pixels, isolated by toggling the renderer for one frame. A lit
            // fraction over the bone rectangle cannot tell a rendered coat from the lit wall behind
            // it (run two measured Q's region at 79% "lit" with no way to say whose pixels those
            // were), and the rectangle is bones, which project even when the mesh draws nothing. Two
            // frames with the camera parked, one with the renderer off: the pixels that change are
            // exactly the figure's — its share of the rectangle says the mesh is drawn, their
            // brightness says it is not a black cut-out.
            Rect figureRegion = Intersect(screenRect, new Rect(0f, 0f, 1f, 1f));
            yield return ParkUntilCameraStable(camera, 2f);
            yield return new WaitForEndOfFrame();
            Texture2D withFigure = ScreenCapture.CaptureScreenshotAsTexture();
            renderer.enabled = false;
            yield return new WaitForEndOfFrame();
            Texture2D withoutFigure = ScreenCapture.CaptureScreenshotAsTexture();
            renderer.enabled = true;

            DiffFigurePixels(withFigure, withoutFigure, figureRegion,
                out float figureShare, out float figureLuma, out int figurePixels, out int regionPixels,
                out string changedBox);
            float backgroundLuma = MeanLuma(withoutFigure, figureRegion);
            if (stage == "classroom_exploration" && withFigure != null)
            {
                yield return RunLightProbe(withFigure, figureRegion, diag);
            }

            if (stage == "q_dialogue" && withoutFigure != null && withFigure != null)
            {
                FullFrameDiff(withFigure, withoutFigure, out int allCount, out string allBox);
                diag.Append(" figAll=").Append(allCount).Append('@').Append(allBox);
                // Luma at the two diff bands and the void between them, with the figure and
                // without: the art shows what changes, these three pairs say what it is.
                // Where the skeleton actually lands on screen, and what scale the mesh is under:
                // the art says the torso paints nothing while two full-height slabs beside it go
                // dark against a bright wall - either the bones are not where the rect thinks or
                // the skinning is being fed a transform nothing offline check sees.
                foreach (string boneName in new[] { "Head", "Hips", "Foot_L", "Hand_L", "Hand_R" })
                {
                    Transform bone = FindBone(renderer, boneName);
                    if (bone == null) continue;
                    Vector3 vp = camera.WorldToViewportPoint(bone.position);
                    diag.Append(' ').Append(boneName).Append("vp=(")
                        .Append(vp.x.ToString("0.00")).Append(',').Append(vp.y.ToString("0.00"))
                        .Append(')');
                }
                diag.Append(" lossyScale=").Append(renderer.transform.lossyScale)
                    .Append(" meshObjPos=").Append(renderer.transform.position)
                    .Append(" rootBonePos=").Append(renderer.rootBone != null ? renderer.rootBone.position.ToString() : "none");

                // Skinning inputs: a bones array shorter than the mesh's bindposes, or a weight
                // index past the bones array, deforms the mesh while every bone still projects
                // exactly where the rect says it is.
                Mesh sharedMesh = renderer.sharedMesh;
                int bindposeCount = sharedMesh != null && sharedMesh.bindposes != null ? sharedMesh.bindposes.Length : -1;
                int boneArrayLength = renderer.bones != null ? renderer.bones.Length : -1;
                int maxWeightIndex = -1;
                if (sharedMesh != null)
                {
                    BoneWeight[] weightsNow = sharedMesh.boneWeights;
                    if (weightsNow != null)
                    {
                        for (int wi = 0; wi < weightsNow.Length; wi++)
                        {
                            BoneWeight bw = weightsNow[wi];
                            int top = Mathf.Max(Mathf.Max(bw.boneIndex0, bw.boneIndex1),
                                Mathf.Max(bw.boneIndex2, bw.boneIndex3));
                            if (top > maxWeightIndex) maxWeightIndex = top;
                        }
                    }
                }
                HumanoidAnimator animatorNow = renderer.GetComponentInParent<HumanoidAnimator>();
                diag.Append(" clip=").Append(animatorNow != null && animatorNow.CurrentClip != null
                    ? animatorNow.CurrentClip.Name + (animatorNow.IsPlaying ? ":playing" : ":paused")
                    : "none");
                foreach (string poseBone in new[] { "Hips", "Spine", "Chest", "Neck", "Head" })
                {
                    Transform pb = FindBone(renderer, poseBone);
                    if (pb == null) continue;
                    Vector3 eul = pb.localRotation.eulerAngles;
                    diag.Append(' ').Append(poseBone).Append("local=(")
                        .Append(eul.x.ToString("0")).Append(',').Append(eul.y.ToString("0"))
                        .Append(',').Append(eul.z.ToString("0")).Append(')');
                }
                // Is the renderer's own bindpose convention right? At a near-rest pose the skin
                // matrix bone.localToWorld x bindpose must be the identity; the CPU-side checks
                // use a separate inverse and cannot see a wrong GPU bindpose.
                Transform headBoneNow = FindBone(renderer, "Head");
                if (headBoneNow != null && sharedMesh != null && sharedMesh.bindposes != null)
                {
                    int headIndex = -1;
                    Transform[] boneArrayNow = renderer.bones;
                    for (int bi = 0; bi < boneArrayNow.Length; bi++)
                    {
                        if (boneArrayNow[bi] == headBoneNow) { headIndex = bi; break; }
                    }

                    if (headIndex >= 0 && headIndex < sharedMesh.bindposes.Length)
                    {
                        Matrix4x4 skinNow = headBoneNow.localToWorldMatrix * sharedMesh.bindposes[headIndex];
                        float worst = 0f;
                        for (int mi = 0; mi < 16; mi++)
                        {
                            float expected = mi % 5 == 0 ? 1f : 0f;
                            worst = Mathf.Max(worst, Mathf.Abs(skinNow[mi] - expected));
                        }
                        diag.Append(" headSkinDelta=").Append(worst.ToString("0.0000"));
                    }
                }
                diag.Append(" mesh=").Append(sharedMesh != null ? sharedMesh.name : "none")
                    .Append(" verts=").Append(sharedMesh != null ? sharedMesh.vertexCount : -1)
                    .Append(" bindposes=").Append(bindposeCount)
                    .Append(" boneArray=").Append(boneArrayLength)
                    .Append(" maxWeightIdx=").Append(maxWeightIndex);

                // Luma profile across the frame at torso height, figure against no-figure: the
                // exact x ranges that go dark when the renderer is off.
                diag.Append(" profA=");
                for (int pi = 0; pi <= 10; pi++)
                {
                    float px = 0.05f + pi * 0.05f;
                    diag.Append(LumaAt(withFigure, px, 0.40f).ToString("0")).Append(',');
                }
                diag.Append(" profB=");
                for (int pi = 0; pi <= 10; pi++)
                {
                    float px = 0.05f + pi * 0.05f;
                    diag.Append(LumaAt(withoutFigure, px, 0.40f).ToString("0")).Append(',');
                }
                diag.Append(" band1A=").Append(LumaAt(withFigure, 0.14f, 0.50f).ToString("0.0"))
                    .Append(" band1B=").Append(LumaAt(withoutFigure, 0.14f, 0.50f).ToString("0.0"))
                    .Append(" voidA=").Append(LumaAt(withFigure, 0.28f, 0.50f).ToString("0.0"))
                    .Append(" voidB=").Append(LumaAt(withoutFigure, 0.28f, 0.50f).ToString("0.0"))
                    .Append(" band2A=").Append(LumaAt(withFigure, 0.45f, 0.50f).ToString("0.0"))
                    .Append(" band2B=").Append(LumaAt(withoutFigure, 0.45f, 0.50f).ToString("0.0"))
                    .Append(" topA=").Append(LumaAt(withFigure, 0.14f, 0.15f).ToString("0.0"))
                    .Append(" topB=").Append(LumaAt(withoutFigure, 0.14f, 0.15f).ToString("0.0"));
                _diagnostics.Add(diag.ToString() + " figArt rows(top->bottom): "
                    + FullFrameDiffArt(withFigure, withoutFigure));
                _diagnostics.Add(diag.ToString() + " lumaArt WITH figure rows(top->bottom): "
                    + LumaArt(withFigure));
                _diagnostics.Add(diag.ToString() + " lumaArt WITHOUT figure rows(top->bottom): "
                    + LumaArt(withoutFigure));
            }

            if (withFigure != null) UnityEngine.Object.Destroy(withFigure);
            if (withoutFigure != null) UnityEngine.Object.Destroy(withoutFigure);

            bool drawnOk = regionPixels >= 400 && figureShare >= 0.20f;
            AddCheck(stage, "figure pixels visible in frame (renderer toggle diff)",
                regionPixels < 400 ? $"region only {regionPixels} px" : $"{figureShare:P1} of {regionPixels} region px changed ({figurePixels} px)",
                ">= 20% with >= 400 region px", drawnOk);
            bool cutoutOk = figurePixels >= 100 && figureLuma >= 24f;
            AddCheck(stage, "figure pixels lit, not a black cut-out",
                figurePixels < 100 ? $"only {figurePixels} figure px" : $"mean luma {figureLuma:0.0} over {figurePixels} px",
                ">= 24 mean luma with >= 100 px", cutoutOk);
            diag.Append(" figureShare=").Append(figureShare.ToString("P1"))
                .Append(" figureLuma=").Append(figureLuma.ToString("0.0"))
                .Append(" figurePx=").Append(figurePixels)
                .Append(" regionPx=").Append(regionPixels)
                .Append(" figBox=").Append(changedBox)
                .Append(" bgLuma=").Append(backgroundLuma.ToString("0.0"));

            // --- 5. the character must be big enough to read (or, for the portrait, the head must
            // hit the layout's 340 px @ 1080 promise, i.e. 340/1080 of the frame height).
            if (dialoguePortrait)
            {
                DialogueShotCamera shotCamera = camera.GetComponent<DialogueShotCamera>();
                bool framing = shotCamera != null && shotCamera.IsFraming;
                AddCheck(stage, "dialogue portrait shot is framing", framing ? "active" : "not active",
                    "DialogueShotCamera.IsFraming", framing);

                Transform head = headBone;
                if (head == null)
                {
                    AddCheck(stage, "Q head bone for portrait", "Head bone not found", "head bone present", false);
                    diag.Append(" head=MISSING");
                }
                else
                {
                    float headFraction = ProjectedSpanFraction(camera, head.position, 0.25f);
                    bool headOk = headFraction >= 0.18f && headFraction <= 0.45f;
                    AddCheck(stage, "Q head size in frame (340px@1080 = 0.315)",
                        $"{headFraction:0.000} of frame height at head ({head.position.x:0.00},{head.position.y:0.00},{head.position.z:0.00})",
                        "0.18 - 0.45", headOk);
                    diag.Append(" head=(").Append(head.position.x.ToString("0.00")).Append(", ")
                        .Append(head.position.y.ToString("0.00")).Append(", ")
                        .Append(head.position.z.ToString("0.00")).Append(") headFraction=")
                        .Append(headFraction.ToString("0.000"));
                }
            }
            else
            {
                float heightFraction = projected ? screenRect.height : 0f;
                bool heightOk = heightFraction >= minHeightFraction;
                AddCheck(stage, "character height in frame",
                    $"{heightFraction:P0} of frame height", $">= {minHeightFraction:P0}", heightOk);
                diag.Append(" heightFraction=").Append(heightFraction.ToString("P0"));
            }

            _diagnostics.Add(diag.ToString());
            Debug.Log("Visual capture frame check " + diag);
        }

        /// <summary>
        /// Reads the same wall, floor and figure patches under three lighting states - as captured,
        /// ambient black, all lights at zero - and appends the nine numbers. State changes are
        /// restored before the coroutine returns; this runs on the last checked frame, so nothing
        /// downstream sees the experiment.
        /// </summary>
        private static IEnumerator RunLightProbe(Texture2D baseline, Rect figureRegion, System.Text.StringBuilder diag)
        {
            const float wallX = 0.15f, wallY = 0.55f;
            const float floorX = 0.50f, floorY = 0.12f;
            float wall0 = LumaAt(baseline, wallX, wallY);
            float floor0 = LumaAt(baseline, floorX, floorY);
            float figure0 = MeanLuma(baseline, figureRegion);

            UnityEngine.Rendering.AmbientMode previousMode = RenderSettings.ambientMode;
            Color previousSky = RenderSettings.ambientSkyColor;
            Color previousEquator = RenderSettings.ambientEquatorColor;
            Color previousGround = RenderSettings.ambientGroundColor;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            yield return new WaitForEndOfFrame();
            Texture2D noAmbient = ScreenCapture.CaptureScreenshotAsTexture();
            float wall1 = noAmbient != null ? LumaAt(noAmbient, wallX, wallY) : -1f;
            float floor1 = noAmbient != null ? LumaAt(noAmbient, floorX, floorY) : -1f;
            float figure1 = noAmbient != null ? MeanLuma(noAmbient, figureRegion) : -1f;
            if (noAmbient != null) UnityEngine.Object.Destroy(noAmbient);

            RenderSettings.ambientMode = previousMode;
            RenderSettings.ambientSkyColor = previousSky;
            RenderSettings.ambientEquatorColor = previousEquator;
            RenderSettings.ambientGroundColor = previousGround;

            UnityEngine.Light[] lights = UnityEngine.Object.FindObjectsOfType<UnityEngine.Light>();
            var previousIntensity = new float[lights.Length];
            var previousEnabled = new bool[lights.Length];
            for (int i = 0; i < lights.Length; i++)
            {
                previousIntensity[i] = lights[i].intensity;
                previousEnabled[i] = lights[i].enabled;
                lights[i].intensity = 0f;
                lights[i].enabled = false;
            }

            yield return new WaitForEndOfFrame();
            Texture2D noLights = ScreenCapture.CaptureScreenshotAsTexture();
            float wall2 = noLights != null ? LumaAt(noLights, wallX, wallY) : -1f;
            float floor2 = noLights != null ? LumaAt(noLights, floorX, floorY) : -1f;
            float figure2 = noLights != null ? MeanLuma(noLights, figureRegion) : -1f;
            if (noLights != null) UnityEngine.Object.Destroy(noLights);

            for (int i = 0; i < lights.Length; i++)
            {
                lights[i].intensity = previousIntensity[i];
                lights[i].enabled = previousEnabled[i];
            }

            diag.Append(" probe wall=").Append(wall0.ToString("0.0"))
                .Append('/').Append(wall1.ToString("0.0"))
                .Append('/').Append(wall2.ToString("0.0"))
                .Append(" floor=").Append(floor0.ToString("0.0"))
                .Append('/').Append(floor1.ToString("0.0"))
                .Append('/').Append(floor2.ToString("0.0"))
                .Append(" figure=").Append(figure0.ToString("0.0"))
                .Append('/').Append(figure1.ToString("0.0"))
                .Append('/').Append(figure2.ToString("0.0"))
                .Append(" (base/noAmbient/noLights)");
        }

        /// <summary>
        /// Every pixel in the whole frame that the renderer toggle changed, with its bounding box:
        /// if a figure's mesh paints somewhere other than its bone rectangle, this finds it.
        /// </summary>
        private static void FullFrameDiff(Texture2D withFigure, Texture2D withoutFigure,
            out int changedCount, out string box)
        {
            changedCount = 0;
            box = "none";
            if (withFigure == null || withoutFigure == null) return;
            if (withFigure.width != withoutFigure.width || withFigure.height != withoutFigure.height) return;

            int width = withFigure.width;
            int height = withFigure.height;
            Color32[] a = withFigure.GetPixels32();
            Color32[] b = withoutFigure.GetPixels32();
            int stride = Mathf.Max(1, Mathf.Min(width, height) / 240);
            int x0 = int.MaxValue, x1 = int.MinValue, y0 = int.MaxValue, y1 = int.MinValue;
            for (int y = 0; y < height; y += stride)
            {
                int row = y * width;
                for (int x = 0; x < width; x += stride)
                {
                    int index = row + x;
                    Color32 ca = a[index];
                    Color32 cb = b[index];
                    int delta = Mathf.Abs(ca.r - cb.r) + Mathf.Abs(ca.g - cb.g) + Mathf.Abs(ca.b - cb.b);
                    if (delta <= 16) continue;
                    changedCount++;
                    if (x < x0) x0 = x;
                    if (x > x1) x1 = x;
                    if (y < y0) y0 = y;
                    if (y > y1) y1 = y;
                }
            }

            if (changedCount > 0)
            {
                box = $"({(float)x0 / width:0.00},{(float)y0 / height:0.00})-({(float)x1 / width:0.00},{(float)y1 / height:0.00})";
            }
        }

        /// <summary>
        /// The full-frame toggle diff as ASCII art, 60 columns across: the shape of what the
        /// renderer's absence changes - silhouette, shadow, or a sliver - without needing the
        /// PNG artifact, which this pipeline cannot download.
        /// </summary>
        private static string FullFrameDiffArt(Texture2D withFigure, Texture2D withoutFigure)
        {
            if (withFigure == null || withoutFigure == null) return "unavailable";
            if (withFigure.width != withoutFigure.width || withFigure.height != withoutFigure.height) return "size-mismatch";

            const int cols = 60;
            const int rows = 24;
            int width = withFigure.width;
            int height = withFigure.height;
            Color32[] a = withFigure.GetPixels32();
            Color32[] b = withoutFigure.GetPixels32();
            int[,] counts = new int[rows, cols];
            int stride = Mathf.Max(1, Mathf.Min(width, height) / 240);
            for (int y = 0; y < height; y += stride)
            {
                int row = y * width;
                int cellY = Mathf.Clamp(y * rows / height, 0, rows - 1);
                for (int x = 0; x < width; x += stride)
                {
                    Color32 ca = a[row + x];
                    Color32 cb = b[row + x];
                    int delta = Mathf.Abs(ca.r - cb.r) + Mathf.Abs(ca.g - cb.g) + Mathf.Abs(ca.b - cb.b);
                    if (delta <= 8) continue;
                    int cellX = Mathf.Clamp(x * cols / width, 0, cols - 1);
                    counts[cellY, cellX]++;
                }
            }

            int max = 1;
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
                if (counts[r, c] > max) max = counts[r, c];

            var art = new StringBuilder(rows * (cols + 3));
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    float density = (float)counts[r, c] / max;
                    art.Append(density <= 0f ? ' '
                        : density < 0.08f ? '.'
                        : density < 0.25f ? ':'
                        : density < 0.5f ? '*'
                        : density < 0.8f ? '#'
                        : '@');
                }

                if (r < rows - 1) art.Append('|');
            }

            return art.ToString();
        }

        /// <summary>
        /// The frame itself as ASCII: ' '=dark, '.'=':','-','+','o','O','@'=bright, seven levels.
        /// Two of these, with and without the figure, show where the body actually is.
        /// </summary>
        private static string LumaArt(Texture2D frame)
        {
            if (frame == null) return "unavailable";
            const int cols = 60;
            const int rows = 24;
            int width = frame.width;
            int height = frame.height;
            Color32[] pixels = frame.GetPixels32();
            var art = new StringBuilder(rows * (cols + 3));
            // Texture rows are bottom-up; row 0 of the art is the TOP of the picture.
            for (int artRow = 0; artRow < rows; artRow++)
            {
                int y = Mathf.Clamp((rows - 1 - artRow) * height / rows, 0, height - 1);
                int rowStart = y * width;
                for (int col = 0; col < cols; col++)
                {
                    int x = Mathf.Clamp(col * width / cols, 0, width - 1);
                    Color32 c = pixels[rowStart + x];
                    int luma = (c.r * 30 + c.g * 59 + c.b * 11) / 100;
                    art.Append(luma < 20 ? ' '
                        : luma < 45 ? '.'
                        : luma < 70 ? ':'
                        : luma < 100 ? '-'
                        : luma < 130 ? '+'
                        : luma < 170 ? 'o'
                        : 'O');
                }

                if (artRow < rows - 1) art.Append('|');
            }

            return art.ToString();
        }

        private static float LumaAt(Texture2D frame, float viewportX, float viewportY)
        {
            if (frame == null) return -1f;
            int x = Mathf.Clamp(Mathf.RoundToInt(viewportX * frame.width), 0, frame.width - 1);
            int y = Mathf.Clamp(Mathf.RoundToInt(viewportY * frame.height), 0, frame.height - 1);
            Color32[] pixels = frame.GetPixels32();
            int total = 0;
            int count = 0;
            for (int dy = -2; dy <= 2; dy++)
            {
                int py = Mathf.Clamp(y + dy, 0, frame.height - 1) * frame.width;
                for (int dx = -2; dx <= 2; dx++)
                {
                    Color32 c = pixels[py + Mathf.Clamp(x + dx, 0, frame.width - 1)];
                    total += (c.r * 30 + c.g * 59 + c.b * 11) / 100;
                    count++;
                }
            }

            return count > 0 ? (float)total / count : -1f;
        }

        private static float MeanLuma(Texture2D frame, Rect region)
        {
            if (frame == null) return -1f;
            int width = frame.width;
            int height = frame.height;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(region.xMin * width), 0, width - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(region.xMax * width), 0, width);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(region.yMin * height), 0, height - 1);
            int y1 = Mathf.Clamp(Mathf.CeilToInt(region.yMax * height), 0, height);
            Color32[] pixels = frame.GetPixels32();
            long total = 0;
            int count = 0;
            int stride = Mathf.Max(1, Mathf.Min(width, height) / 240);
            for (int y = y0; y < y1; y += stride)
            {
                int row = y * width;
                for (int x = x0; x < x1; x += stride)
                {
                    Color32 c = pixels[row + x];
                    total += (c.r * 30 + c.g * 59 + c.b * 11) / 100;
                    count++;
                }
            }

            return count > 0 ? (float)total / count : -1f;
        }

        /// <summary>
        /// Waits until the camera has stopped moving (four consecutive frames under a tenth of a
        /// millimetre and a hundredth of a degree), so the renderer-toggle diff below measures the
        /// figure and not the last of the follow camera's damping.
        /// </summary>
        private static IEnumerator ParkUntilCameraStable(Camera camera, float maxSeconds)
        {
            float deadline = Time.realtimeSinceStartup + maxSeconds;
            Vector3 lastPosition = camera.transform.position;
            Quaternion lastRotation = camera.transform.rotation;
            int stillFrames = 0;
            while (Time.realtimeSinceStartup < deadline && stillFrames < 4)
            {
                yield return null;
                bool still = (camera.transform.position - lastPosition).sqrMagnitude < 1e-8f
                    && Quaternion.Angle(camera.transform.rotation, lastRotation) < 0.01f;
                stillFrames = still ? stillFrames + 1 : 0;
                lastPosition = camera.transform.position;
                lastRotation = camera.transform.rotation;
            }
        }

        /// <summary>
        /// Pixels that differ between the frame with the figure and the frame without it, inside the
        /// given normalised region. Share = how much of the region the figure's silhouette covers;
        /// luma = mean brightness of those pixels (a black cut-out diffs just as hard as a coat, so
        /// share alone cannot tell them apart).
        /// </summary>
        private static void DiffFigurePixels(Texture2D withFigure, Texture2D withoutFigure, Rect region,
            out float share, out float meanLuma, out int figurePixels, out int regionPixels, out string changedBox)
        {
            share = 0f;
            meanLuma = 0f;
            figurePixels = 0;
            regionPixels = 0;
            changedBox = "none";
            if (withFigure == null || withoutFigure == null) return;
            if (withFigure.width != withoutFigure.width || withFigure.height != withoutFigure.height) return;

            int width = withFigure.width;
            int height = withFigure.height;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(region.xMin * width), 0, width - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(region.xMax * width), 0, width);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(region.yMin * height), 0, height - 1);
            int y1 = Mathf.Clamp(Mathf.CeilToInt(region.yMax * height), 0, height);
            if (x1 - x0 < 4 || y1 - y0 < 4) return;

            Color32[] a = withFigure.GetPixels32();
            Color32[] b = withoutFigure.GetPixels32();
            int stride = Mathf.Max(1, Mathf.Min(width, height) / 240);
            int lumaSum = 0;
            int changedX0 = int.MaxValue, changedX1 = int.MinValue;
            int changedY0 = int.MaxValue, changedY1 = int.MinValue;
            for (int y = y0; y < y1; y += stride)
            {
                int row = y * width;
                for (int x = x0; x < x1; x += stride)
                {
                    int index = row + x;
                    Color32 ca = a[index];
                    Color32 cb = b[index];
                    int delta = Mathf.Abs(ca.r - cb.r) + Mathf.Abs(ca.g - cb.g) + Mathf.Abs(ca.b - cb.b);
                    regionPixels++;
                    if (delta <= 8) continue;
                    figurePixels++;
                    lumaSum += (ca.r * 30 + ca.g * 59 + ca.b * 11) / 100;
                    if (x < changedX0) changedX0 = x;
                    if (x > changedX1) changedX1 = x;
                    if (y < changedY0) changedY0 = y;
                    if (y > changedY1) changedY1 = y;
                }
            }

            if (regionPixels == 0) return;
            share = (float)figurePixels / regionPixels;
            meanLuma = figurePixels > 0 ? (float)lumaSum / figurePixels : 0f;
            if (figurePixels > 0)
            {
                changedBox = $"({(float)changedX0 / width:0.00},{(float)changedY0 / height:0.00})-({(float)changedX1 / width:0.00},{(float)changedY1 / height:0.00})";
            }
        }

        private void AddCheck(string stage, string name, string actual, string limit, bool passed)
        {
            _checks.Add(new FrameCheck { stage = stage, name = name, actual = actual, limit = limit, passed = passed });
        }

        private static string RayHitName(Camera camera, Vector3 viewportPoint)
        {
            Ray ray = camera.ViewportPointToRay(viewportPoint);
            return Physics.Raycast(ray, out RaycastHit hit, 200f) ? hit.collider.name : "(nothing)";
        }

        /// <summary>
        /// Fraction of sampled pixels that are near-black (or, with <paramref name="lit"/>, that are
        /// lit). Strided sampling: a couple of thousand pixels are enough to judge a frame, and the
        /// check runs inside the capture budget three times per resolution.
        /// </summary>
        private static float SampleFraction(Texture2D texture, Rect normalized, bool lit,
            out float complement, out int count)
        {
            complement = 0f;
            count = 0;
            if (texture == null) return 1f;

            int width = texture.width;
            int height = texture.height;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(normalized.xMin * width), 0, width - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(normalized.xMax * width), 0, width);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(normalized.yMin * height), 0, height - 1);
            int y1 = Mathf.Clamp(Mathf.CeilToInt(normalized.yMax * height), 0, height);
            if (x1 - x0 < 4 || y1 - y0 < 4) return 1f;

            Color32[] pixels = texture.GetPixels32();
            int stride = Mathf.Max(1, Mathf.Min(width, height) / 240);
            int litHits = 0;
            int blackHits = 0;
            int total = 0;
            for (int y = y0; y < y1; y += stride)
            {
                int row = y * width;
                for (int x = x0; x < x1; x += stride)
                {
                    Color32 c = pixels[row + x];
                    int max = c.r > c.g ? c.r : c.g;
                    if (c.b > max) max = c.b;
                    if (max >= (lit ? 24 : 32)) litHits++;
                    if (c.r < 12 && c.g < 12 && c.b < 12) blackHits++;
                    total++;
                }
            }

            count = total;
            if (total == 0) return 1f;
            complement = lit ? 1f - (float)litHits / total : (float)litHits / total;
            return lit ? (float)litHits / total : (float)blackHits / total;
        }

        /// <summary>
        /// The character's screen rectangle from the bones the pose actually moves. renderer.bounds
        /// is not used: CI measured that box at 4.6 m tall for a figure whose committed bytes are
        /// 0.54 x 1.80 x 0.375 m, so whatever Unity reports there is not what the player sees — the
        /// bones are the pose's own truth, and a frame check has to measure that. The crown (head +
        /// 0.25 m) is included so the rectangle reaches the top of the head; falls back to
        /// renderer.bounds only when the renderer carries no usable bones at all.
        /// </summary>
        private static Rect CharacterScreenRect(SkinnedMeshRenderer renderer, Camera camera, Transform head, out bool projected)
        {
            List<Vector3> points = new List<Vector3>(8);
            Transform[] bones = renderer.bones;
            if (bones != null)
            {
                for (int i = 0; i < bones.Length; i++)
                {
                    Transform bone = bones[i];
                    if (bone == null) continue;
                    switch (bone.name)
                    {
                        case "Head":
                        case "Hips":
                        case "Foot_L":
                        case "Foot_R":
                        case "Hand_L":
                        case "Hand_R":
                            points.Add(bone.position);
                            break;
                    }
                }
            }

            if (head != null) points.Add(head.position + Vector3.up * 0.25f);
            if (points.Count < 2) return ScreenRect(renderer.bounds, camera, out projected);

            projected = true;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 screen = camera.WorldToScreenPoint(points[i]);
                if (screen.z <= 0f) projected = false;
                minX = Mathf.Min(minX, screen.x);
                maxX = Mathf.Max(maxX, screen.x);
                minY = Mathf.Min(minY, screen.y);
                maxY = Mathf.Max(maxY, screen.y);
            }

            return new Rect(minX / Screen.width, minY / Screen.height,
                (maxX - minX) / Screen.width, (maxY - minY) / Screen.height);
        }

        /// <summary>The character's world bounds projected to normalised screen space. Fallback only.</summary>
        private static Rect ScreenRect(Bounds bounds, Camera camera, out bool projected)
        {
            projected = true;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            Vector3 c = bounds.center;
            Vector3 e = bounds.extents;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new Vector3(
                    c.x + ((i & 1) == 0 ? -e.x : e.x),
                    c.y + ((i & 2) == 0 ? -e.y : e.y),
                    c.z + ((i & 4) == 0 ? -e.z : e.z));
                Vector3 screen = camera.WorldToScreenPoint(corner);
                if (screen.z <= 0f) projected = false;
                minX = Mathf.Min(minX, screen.x);
                maxX = Mathf.Max(maxX, screen.x);
                minY = Mathf.Min(minY, screen.y);
                maxY = Mathf.Max(maxY, screen.y);
            }

            return new Rect(minX / Screen.width, minY / Screen.height,
                (maxX - minX) / Screen.width, (maxY - minY) / Screen.height);
        }

        /// <summary>World-space vertical span projected as a fraction of the frame height.</summary>
        private static float ProjectedSpanFraction(Camera camera, Vector3 from, float metres)
        {
            Vector3 a = camera.WorldToScreenPoint(from);
            Vector3 b = camera.WorldToScreenPoint(from + Vector3.up * metres);
            if (a.z <= 0f || b.z <= 0f) return 0f;
            return Mathf.Abs(b.y - a.y) / Screen.height;
        }

        private static Transform FindBone(SkinnedMeshRenderer renderer, string boneName)
        {
            Transform[] bones = renderer.bones;
            if (bones == null) return null;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null && bones[i].name == boneName) return bones[i];
            }

            return null;
        }

        private static float IntersectionArea(Rect a, Rect b)
        {
            Rect i = Intersect(a, b);
            return i.width * i.height;
        }

        private static Rect Intersect(Rect a, Rect b)
        {
            float xMin = Mathf.Max(a.xMin, b.xMin);
            float xMax = Mathf.Min(a.xMax, b.xMax);
            float yMin = Mathf.Max(a.yMin, b.yMin);
            float yMax = Mathf.Min(a.yMax, b.yMax);
            if (xMax <= xMin || yMax <= yMin) return Rect.zero;
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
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
                checks = new List<FrameCheck>(_checks),
                diagnostics = new List<string>(_diagnostics),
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
