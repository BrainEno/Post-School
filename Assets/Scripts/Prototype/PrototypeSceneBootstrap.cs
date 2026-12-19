using System;
using System.Collections;
using System.Linq;
using PostSchool.Character;
using PostSchool.Core;
using PostSchool.Dialogue;
using PostSchool.Interaction;
using PostSchool.Narrative;
using PostSchool.Persistence;
using PostSchool.Ui;
using PostSchool.Ui.Design;
using PostSchool.Ui.Menu;
using PostSchool.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PostSchool.Prototype
{
    /// <summary>
    /// Wires the first playable slice in the prototype scene. The classroom itself is composed from
    /// Assets/Resources/World/classroom_layout.json by ClassroomBuilder; the protagonist is built by
    /// SkinnedCharacterBuilder (see Assets/Scripts/Character). Character rules and dialogue content live
    /// in their own model/data files.
    /// </summary>
    public sealed class PrototypeSceneBootstrap : MonoBehaviour
    {
        private const string DialogueResourcePath = "Dialogue/classroom_opening";
        private const string TeacherDialogueResourcePath = "Dialogue/classroom_teacher_n";
        private const string ImaginationResourcePath = "Dialogue/imagination_biology_teacher";
        private const string TeacherRevisitResourcePath = "Dialogue/classroom_teacher_n_revisit";
        private const string SheetTextResourcePath = "CharacterSheet/character_sheet_text_placeholder";
        private const string InnerVoiceResourcePath = "CharacterSheet/inner_voice";
        private const string CharacterRulesResourcePath = "Character/character_rules";
        private const string ClassroomLayoutResourcePath = "World/classroom_layout";

        /// <summary>The campus shell around the room. Massing only; see CampusShellBuilder.</summary>
        private const string CampusShellResourcePath = "World/campus_shell";

        /// <summary>
        /// The objective flag the walk-in sets, and the only thing that decides whether she can be
        /// talked to. It is a constant because it is read in two places by design: the animator writes
        /// it, the flag handler reads it.
        /// </summary>
        private const string TeacherArrivedFlag = "teacher_arrived";

        private WorldSurfaceLibrary _surfaces;

        /// <summary>The campus around the room, or null when its data is missing.</summary>
        private GameObject _campusRoot;
        private CampusShellBuilder.ShellMaterials _campusMaterials;
        private ClassroomLayout _layout;
        private CharacterBuild _characterBuild;
        private StoryState _storyState;
        private CharacterSheetView _characterSheet;

        /// <summary>The growth dossier (C). Opens only after the creation sheet has been confirmed.</summary>
        private CharacterDossierView _dossier;

        /// <summary>The right-edge status rail. Visible only while the classroom itself owns the screen.</summary>
        private ClassroomHudView _hud;

        /// <summary>Numbers and ids for skills, checks, and the experience curve. Loaded once at start.</summary>
        private CharacterRules _rules;

        /// <summary>Experience, level and skill levels. Owned here; the dossier and dialogue only read or request changes.</summary>
        private CharacterProgression _progression;
        private DialoguePresenter _dialoguePresenter;
        private InnerVoice _innerVoice;
        private PlayerMovement _playerMovement;
        private PlayerInteractor _playerInteractor;
        private CharacterController _playerCharacterController;
        private SkinnedFigure _protagonist;
        private HumanoidAnimator _protagonistAnimator;
        // One face driver per figure, on purpose: the whole point of the profiles is that no two of them
        // are alike, so there is nothing to share and no shared clock that could synchronise a blink.
        private HumanoidFaceDriver _protagonistFace;
        private HumanoidFaceDriver _qFace;
        private HumanoidFaceDriver _teacherFace;
        private HumanoidFaceDriver _imaginedFace;
        private SkinnedFigure _qFigure;

        /// <summary>The dialogue portrait, cut to while a panel is open (docs/VISUAL_FIDELITY_PLAN.md stage 1).</summary>
        private DialogueShotCamera _shotCamera;

        /// <summary>The room's authored exploration shots, cut to while the player stands on their floor
        /// (same stage of the same plan). They share the camera, so this is the object that has to be told
        /// when someone else is holding it.</summary>
        private FixedShotDirector _fixedShots;
        private HumanoidAnimator _qAnimator;
        private SkinnedFigure _teacherFigure;
        private HumanoidAnimator _teacherAnimator;
        private HumanoidClip _wakeClip;
        private HumanoidClip _idleClip;
        private HumanoidClip _idleLeftClip;
        private HumanoidClip _idleRightClip;
        private HumanoidClip _qIdleClip;
        private HumanoidClip _qTurnClip;
        private HumanoidClip _qAwayClip;
        private HumanoidClip _qGlanceClip;

        /// <summary>Where Q comes to a stop beside the protagonist's desk. One number, so the walk and
        /// the beat that turns him to the set square cannot drift apart.</summary>
        private static readonly Vector3 QDestination = new Vector3(-1.9f, 0f, -0.1f);

        /// <summary>The set square on the podium, which one authored line tells Q to look at.</summary>
        /// <summary>
        /// The mark the ruler's trigger is centred on when there is no layout to read. It used to be the
        /// only copy of the ruler's position, which is why it could disagree with the podium; now
        /// <see cref="ClassroomBuilder.SetSquareRestPosition"/> is the copy that matters and this is a
        /// fallback for a headless build. Kept in the same file so the two cannot be read apart.
        /// </summary>
        private static readonly Vector3 SetSquarePosition = new Vector3(0f, 0f, 0f);

        /// <summary>The yaw Q is created with, before he walks to the desk.</summary>
        private const float ClassmateQFacing = 128f;

        /// <summary>
        /// Where the protagonist stands to wake up. Q's approach ends by turning him to face this point,
        /// so by the time any dialogue beat plays his facing is this, not <see cref="ClassmateQFacing"/>.
        /// </summary>
        private static readonly Vector3 ProtagonistStandingPosition = new Vector3(0f, 1f, -0.75f);
        private HumanoidClip _teacherIdleClip;

        /// <summary>The three walks, one per figure, each built from that figure's own gait profile and
        /// its own limb lengths (docs/VISUAL_FIDELITY_PLAN.md stage 3). Built once, at scene build, so a
        /// profile that does not fit a skeleton fails at load rather than on the first step.</summary>
        private HumanoidClip _protagonistWalkClip;
        private HumanoidClip _protagonistWalkLeftClip;
        private HumanoidClip _protagonistWalkRightClip;
        private HumanoidClip _qWalkClip;
        private HumanoidClip _teacherWalkClip;
        private GaitPlayer _playerGait;
        private Transform _qStudentRoot;
        private Transform _teacherRoot;
        private Inspectable _teacherTarget;
        private DialogueRunner _openingRunner;
        private DialogueRunner _teacherRunner;
        private DialogueRunner _imaginationRunner;
        private InsightLedger _insight;
        private SkinnedFigure _imaginedTeacherB;
        private SkinnedFigure _imaginedTeacherGhost;
        private Transform _imaginedTeacherRoot;
        private DialogueRunner _teacherRevisitRunner;
        private QuizScene _activeScene;
        private bool _openingFinished;
        private Vector3 _teacherMark;
        private float _teacherYaw;
        private Transform _curtain;
        private CurtainScene _curtainScene;
        private GameObject _classroomRoot;
        private Text _interactionPrompt;
        private Inspectable _qTarget;
        private float _temporaryPromptUntil;
        private bool _worldPaused;
        private bool _buildComplete;
        private int _activeSlot = 1;
        private bool _preferencesSubscribed;
        private bool _saveLoadFeedbackActive;
        private bool _openingSequenceActive;

        /// <summary>
        /// Whether the classroom opening has been started at least once. A fresh build starts on the
        /// allocation sheet and starts the opening only after Confirm; a returning player or a save
        /// load has already seen it, so CompleteCharacterBuild must not replay the wake animation.
        /// </summary>
        private bool _openingStarted;

        /// <summary>Q's Inspectable, exposed for PlayMode tests.</summary>
        public Inspectable QTarget => _qTarget;

        /// <summary>N's Inspectable, exposed for PlayMode tests.</summary>
        public Inspectable NTarget => _teacherTarget;

        /// <summary>The character attribute build, exposed for PlayMode tests.</summary>
        public CharacterBuild Build => _characterBuild;

        /// <summary>Whether attribute allocation is complete, exposed for PlayMode tests.</summary>
        public bool BuildComplete => _buildComplete;

        /// <summary>The slot the F5/F9 shortcuts and the front-end pause menu currently address.</summary>
        public int ActiveSaveSlot => _activeSlot;

        /// <summary>
        /// True while a scene-owned overlay must keep Esc for itself. The front end uses this so the
        /// pause menu never opens over a dialogue, the paper sheet, the dossier or the curtain card.
        /// </summary>
        public bool IsFrontEndBlocked =>
            _openingSequenceActive ||
            (_dialoguePresenter != null && _dialoguePresenter.IsActive) ||
            (_characterSheet != null && _characterSheet.IsVisible) ||
            (_dossier != null && _dossier.IsVisible) ||
            CurtainSceneActive;

        /// <summary>Whether the scripted wake-up and teacher entrance are still running.</summary>
        public bool OpeningSequenceActive => _openingSequenceActive;

        /// <summary>Whether Q's authored prologue has finished.</summary>
        public bool OpeningFinished => _openingFinished;

        /// <summary>The classroom layout, exposed for PlayMode tests.</summary>
        public ClassroomLayout Layout => _layout;

        /// <summary>The curtain transform, exposed for PlayMode tests.</summary>
        public Transform CurtainTransform => _curtain;

        /// <summary>The protagonist's animator, exposed for PlayMode tests.</summary>
        public HumanoidAnimator ProtagonistAnimator => _protagonistAnimator;

        /// <summary>Updates the interaction prompt text, exposed for PlayMode tests.</summary>
        public void UpdateInteractionPrompt()
        {
            if (_interactionPrompt != null)
            {
                _interactionPrompt.text = _worldPaused ? string.Empty : (_buildComplete ? "对话可用" : "属性分配");
                SyncPromptPlate();
            }
        }

        /// <summary>The current interaction prompt text, exposed for PlayMode tests.</summary>
        public string InteractionPromptText => _interactionPrompt != null ? _interactionPrompt.text : string.Empty;

        /// <summary>
        /// Entry gate. The classroom is never the first screen: the owner opened this scene directly in
        /// the Editor and saw the allocation sheet with no menu at all. Unless the front end left a
        /// real start/load message, hand control back to the Boot scene so the three-item main menu
        /// is shown first. Disabling the component stops Start() from building the classroom during
        /// the one frame before the scene switch completes.
        /// </summary>
        private void Awake()
        {
            if (GameLaunchRequest.HasPendingRequest) return;
            enabled = false;
            SceneManager.LoadScene(FrontEndShell.BootSceneName);
        }

        private void Start()
        {
            _surfaces = new WorldSurfaceLibrary();
            BuildClassroom();
            CinematicLightingRig.Configure(transform, _layout);
            CreatePlayerAndCamera();

            // The cast stands in the empty front band, never inside the seating grid.
            CreateClassmateQ(new Vector3(-2.9f, 0f, 1.1f), ClassmateQFacing);
            CreateTeacherN();
            CreateImaginedTeacherB();
            // Neither prop is a cube any more, so neither owns a visible mesh here: the bag is geometry on
            // the protagonist's own back (SkinnedFigureFactory.BuildBag) and the ruler is geometry on the
            // lectern (ClassroomBuilder.BuildSetSquare). What the room needs from this file is only the
            // reach — an invisible trigger with a stable id, parented to the thing it inspects so it
            // cannot be left behind by the object it belongs to.
            CreateInspectableVolume("schoolbag", "书包",
                "【待作者审定】深蓝的帆布，洗到起毛。侧袋里插着一支没盖笔帽的笔，笔杆上咬过的牙印还在。",
                _playerCharacterController.transform,
                BagVolumeLocalPosition(), new Vector3(0.54f, 0.48f, 0.34f));
            CreateInspectableVolume("set_square", "三角尺",
                "【待作者审定】三十度那一角磨得发亮，尺面上五道刻度是用刻刀补的，补得歪。",
                null, ClassroomBuilder.SetSquareRestPosition(_layout),
                new Vector3(0.30f, 0.18f, 0.10f));
            // No "classroom_exit" placeholder: the curtain now occupies that doorway, and two triggers
            // in the same gap would fight over the interaction raycast.

            TextAsset dialogueAsset = Resources.Load<TextAsset>(DialogueResourcePath);
            if (dialogueAsset == null)
            {
                throw new InvalidOperationException($"Missing dialogue resource '{DialogueResourcePath}'. Check Assets/Resources/{DialogueResourcePath}.json and its import status.");
            }

            DialogueScript script = DialogueScript.FromJson(dialogueAsset.text);

            // N's scene is a separate script because it starts where the opening ends: the prologue
            // belongs to Q, and the substitute's first class is its own file with its own start node.
            // Two runners over one StoryState is what keeps the prologue's text untouched.
            TextAsset teacherAsset = Resources.Load<TextAsset>(TeacherDialogueResourcePath);
            if (teacherAsset == null)
            {
                throw new InvalidOperationException($"Missing dialogue resource '{TeacherDialogueResourcePath}'. Check Assets/Resources/{TeacherDialogueResourcePath}.json and its import status.");
            }

            DialogueScript teacherScript = DialogueScript.FromJson(teacherAsset.text);

            TextAsset revisitAsset = Resources.Load<TextAsset>(TeacherRevisitResourcePath);
            if (revisitAsset == null)
            {
                throw new InvalidOperationException($"Missing dialogue resource '{TeacherRevisitResourcePath}'. Check Assets/Resources/{TeacherRevisitResourcePath}.json and its import status.");
            }

            DialogueScript revisitScript = DialogueScript.FromJson(revisitAsset.text);
            _storyState = new StoryState();
            _storyState.FlagChanged += OnStoryFlagChanged;
            _characterBuild = new CharacterBuild();
            _rules = LoadCharacterRules();
            _progression = new CharacterProgression(_rules);
            _insight = new InsightLedger();
            CharacterSheetText sheetText = LoadSheetText();

            Canvas canvas = PrototypeUiFactory.CreateCanvas();
            CreateInteractionPrompt(canvas.transform);
            _characterSheet = canvas.gameObject.AddComponent<CharacterSheetView>();
            _characterSheet.Initialize(canvas.transform, _characterBuild, sheetText, CompleteCharacterBuild);
            InnerVoiceText innerVoiceText = LoadInnerVoiceText();
            _innerVoice = new InnerVoice(_characterBuild, innerVoiceText.AllLines(), innerVoiceText.status, innerVoiceText.draftNotice);

            _dossier = canvas.gameObject.AddComponent<CharacterDossierView>();
            _dossier.Initialize(canvas.transform, _characterBuild, _progression, sheetText, CanOpenDossier, OnDossierVisibilityChanged);

            // The status rail reads the same build/progression/insight the sheet and dossier do and
            // yields whenever a scene-owned screen (IsFrontEndBlocked) takes over. Its row action
            // opens the dossier on that attribute, so the rail is a table of contents, not a second
            // character sheet.
            _hud = canvas.gameObject.AddComponent<ClassroomHudView>();
            _hud.Initialize(canvas.transform, _characterBuild, _progression, _insight,
                () => _buildComplete,
                () => IsFrontEndBlocked,
                () => _activeSlot,
                attribute =>
                {
                    if (_dossier != null) _dossier.OpenAttribute(attribute);
                });
            _dialoguePresenter = canvas.gameObject.AddComponent<DialoguePresenter>();
            _openingRunner = new DialogueRunner(script, _storyState, _characterBuild, null, _progression);
            _teacherRunner = new DialogueRunner(teacherScript, _storyState, _characterBuild, null, _progression);

            // The imagined lesson is the only scene that pays out: it awards insight, so it needs the
            // ledger, and it is built with the same character build the attribute checks resolve against.
            TextAsset imaginationAsset = Resources.Load<TextAsset>(ImaginationResourcePath);
            if (imaginationAsset == null)
            {
                throw new InvalidOperationException($"Missing dialogue resource '{ImaginationResourcePath}'.");
            }

            _imaginationRunner = new DialogueRunner(
                DialogueScript.FromJson(imaginationAsset.text), _storyState, _characterBuild, _insight, _progression);
            _teacherRevisitRunner = new DialogueRunner(revisitScript, _storyState, _characterBuild, null, _progression);
            _dialoguePresenter.Initialize(canvas.transform, _openingRunner, PauseWorldForDialogue, HandleDialogueEnded, _innerVoice, _characterBuild);

            // The front end leaves one message for this scene. A test that loads the prototype by name
            // without a request sees no message and keeps the original fresh-game boot.
            GameLaunchMode launchMode;
            int launchSlot;
            bool launchedFromFrontEnd = GameLaunchRequest.TryConsume(out launchMode, out launchSlot);
            _activeSlot = GameSaveCatalog.ClampSlot(launchedFromFrontEnd ? launchSlot : GameLaunchRequest.ActiveSlotIndex);
            bool restoredFromSlot = false;
            if (launchedFromFrontEnd && launchMode == GameLaunchMode.LoadGame)
            {
                restoredFromSlot = TryRestoreStartupSave(_activeSlot, out string loadError);
                if (!restoredFromSlot) ShowTemporaryPrompt("读取失败：" + loadError);
            }

            if (restoredFromSlot)
            {
                // A loaded character has already woken up once. Replaying the wake clip would put the
                // body back on the desk while the story flags say the class has moved on.
                _openingStarted = true;
                _openingFinished = _storyState.CopyObjectiveFlags().Length > 0
                    || _storyState.CopyRecollectionFlags().Length > 0
                    || _progression.Experience > 0;
            }

            // After the sheet exists, so the scene has the same build object the sheet spends points on.
            CreateCurtainInteraction(canvas);

            // The subscription above was made before the teacher existed, and a flag can be set before
            // her trigger does: sync once here so the room starts in the state the save describes.
            RefreshTeacherPresence();

            _playerMovement.InputEnabled = false;
            _playerMovement.enabled = false;
            _playerInteractor.enabled = false;
            _playerCharacterController.enabled = false;
            // The allocation sheet is the first screen: a fresh build opens straight onto the five
            // attributes, and the classroom opening (the wake animation, Q's approach, N's entry and
            // the opening dialogue) waits in CompleteCharacterBuild until the player confirms. A
            // returning build keeps its old boot: the sheet stays hidden and the opening plays.
            _characterSheet.SetVisible(!_buildComplete);
            SetPrompt(string.Empty);
            if (_buildComplete)
            {
                if (restoredFromSlot)
                {
                    _openingSequenceActive = false;
                    CompleteCharacterBuild();
                }
                else
                {
                    _openingSequenceActive = true;
                    _openingStarted = true;
                    StartCoroutine(PlayClassroomOpening());
                }
            }

            GamePreferences.Changed += ApplyGamePreferences;
            _preferencesSubscribed = true;
            ApplyGamePreferences();

            // One 16:9 stage for the paper sheet, dossier, dialogue and prompts. Installing it after
            // all views exist keeps their names and hierarchy paths unchanged for tests and capture.
            UiSafeStage.Install(canvas, VisualIdentity.Backdrop);
        }

        private void Update()
        {
            if (_interactionPrompt == null || _dialoguePresenter == null) return;

            // C 键打开/关闭角色表：在对话和幕布场景之外可用，用于查看属性并花 earned points 加点。
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.cKey.wasPressedThisFrame && _characterSheet != null && !_buildComplete)
            {
                if (!_characterSheet.IsVisible)
                {
                    _characterSheet.SetVisible(true);
                    _characterSheet.SetInteractive(true);
                }
                else
                {
                    _characterSheet.SetVisible(false);
                }
                return;
            }

            // A scene-owned screen takes the whole prompt with it: a stale "press E" line under the
            // dialogue column or the paper sheet reads as a bug, not as a hint. The prompt is
            // rewritten from scratch the frame the classroom owns the view again.
            if (_openingSequenceActive
                || (_curtainScene != null && _curtainScene.IsOpen)
                || _dialoguePresenter.IsActive
                || (_characterSheet != null && _characterSheet.IsVisible)
                || (_dossier != null && _dossier.IsVisible))
            {
                SetPrompt(string.Empty);
                return;
            }

            HandleSaveLoadShortcuts();
            if (_saveLoadFeedbackActive && Time.unscaledTime >= _temporaryPromptUntil)
            {
                if (_characterSheet != null) _characterSheet.SetFeedback(string.Empty);
                _saveLoadFeedbackActive = false;
            }

            if (Time.unscaledTime < _temporaryPromptUntil)
            {
                SyncPromptPlate();
                return;
            }

            if (!_buildComplete)
            {
                SetPrompt("先完成五项属性的点数分配。\nF5 保存 · F9 读取");
                return;
            }

            Inspectable target = _playerInteractor != null ? _playerInteractor.Target : null;
            SetPrompt(target != null
                ? $"按 E 互动：{target.DisplayName}\nF5 保存 · F9 读取 · C 角色档案"
                : "WASD / 方向键移动 · 靠近人物或物件后按 E 互动\nF5 保存 · F9 读取 · C 角色档案");
        }

        private void OnDisable()
        {
            RestoreWorldState();
        }

        private void OnDestroy()
        {
            RestoreWorldState();
            if (_preferencesSubscribed)
            {
                GamePreferences.Changed -= ApplyGamePreferences;
                _preferencesSubscribed = false;
            }

            if (_storyState != null) _storyState.FlagChanged -= OnStoryFlagChanged;

            // Meshes are runtime objects: Unity does not collect them with the GameObjects.
            if (_protagonist != null) _protagonist.DisposeMesh();
            if (_qFigure != null) _qFigure.DisposeMesh();

            // The shell's materials are copies of the room's, so they are not in the library's books.
            if (_campusMaterials != null)
            {
                _campusMaterials.Dispose();
                _campusMaterials = null;
            }

            if (_surfaces != null)
            {
                _surfaces.Dispose();
                _surfaces = null;
            }
        }

        /// <summary>
        /// The building the classroom sits inside, and the courtyard below it. Built after the room and
        /// never touching it: the shell skips the column the room occupies on every floor.
        ///
        /// A missing shell is not fatal. The prototype's room still works without a building around it,
        /// and a scene that refuses to start because a scenery file is absent is worse than a scene with
        /// an honest hole in the sky.
        /// </summary>
        private void BuildCampusShell()
        {
            TextAsset shellAsset = Resources.Load<TextAsset>(CampusShellResourcePath);
            if (shellAsset == null)
            {
                Debug.LogWarning(
                    $"Missing campus shell '{CampusShellResourcePath}'. Check Assets/Resources/{CampusShellResourcePath}.json. " +
                    "The classroom will stand on its own.");
                return;
            }

            CampusShellLayout shell = CampusShellLayout.FromJson(shellAsset.text, CampusShellResourcePath);
            _campusRoot = CampusShellBuilder.Build(shell, _surfaces, transform, out _campusMaterials);
        }

        private void BuildClassroom()
        {
            TextAsset layoutAsset = Resources.Load<TextAsset>(ClassroomLayoutResourcePath);
            if (layoutAsset == null)
            {
                throw new InvalidOperationException(
                    $"Missing classroom layout '{ClassroomLayoutResourcePath}'. Check Assets/Resources/{ClassroomLayoutResourcePath}.json.");
            }

            _layout = ClassroomLayout.FromJson(layoutAsset.text, ClassroomLayoutResourcePath);
            _classroomRoot = ClassroomBuilder.Build(_layout, _surfaces, transform);
            BuildCampusShell();

            // The curtain that stands where the front wall should be. Its id is part of the scene's
            // contract (CurtainScene), so a rename fails here instead of failing silently at dusk.
            Transform curtain = _classroomRoot.transform.Find(ClassroomBuilder.FrontCurtainName);
            if (curtain == null)
            {
                throw new InvalidOperationException($"The classroom has no '{ClassroomBuilder.FrontCurtainName}'.");
            }

            _curtain = curtain;

            // The exit trigger must sit in a doorway the layout actually cut, or the prologue has no end.
            if (Array.Find(_layout.doors, door => door.id == ClassroomBuilder.ExitDoorId) == null)
            {
                throw new InvalidOperationException("The classroom layout has no front exit door; the prologue cannot end.");
            }

            if (ClassroomBuilder.SeatPositions(_layout).Count() != 24)
            {
                throw new InvalidOperationException("The classroom layout must place exactly 24 seats.");
            }
        }

        /// <summary>
        /// Q, built the same way the protagonist is: proportions -> skeleton -> one skinned mesh. This
        /// method was called but never defined at HEAD, which meant the whole assembly did not compile;
        /// it is written here rather than worked around, because Q is the figure the opening camera is
        /// pointed at.
        /// </summary>
        private void CreateClassmateQ(Vector3 position, float yawDegrees)
        {
            _qFigure = SkinnedCharacterBuilder.Create(
                "Q",
                transform,
                position,
                yawDegrees,
                HumanoidProportions.Classmate(),
                FigureRole.ClassmateQ,
                _surfaces.CreateCharacterSkin(FigureRole.ClassmateQ));

            _qStudentRoot = _qFigure.Root;
            _qAnimator = _qStudentRoot.gameObject.AddComponent<HumanoidAnimator>();
            _qAnimator.Initialize(_qFigure);
            _qFace = BindFaceDriver(_qStudentRoot.gameObject, _qFigure, FigureRole.ClassmateQ, _qFace);
            _qAnimator.ClipFinished -= HandleQBeatFinished;
            _qAnimator.ClipFinished += HandleQBeatFinished;

            // Q keeps the trigger the old placeholder capsule had, so "press E on Q" still starts the
            // prologue. The name marker is only for the greybox camera, and it is the same one.
            CapsuleCollider reach = _qStudentRoot.gameObject.AddComponent<CapsuleCollider>();
            reach.isTrigger = true;
            reach.center = new Vector3(0f, 0.8f, 0f);
            reach.radius = 0.42f;
            reach.height = 1.58f;

            _qTarget = _qStudentRoot.gameObject.AddComponent<Inspectable>();
            _qTarget.Configure("classmate_q", "Q", "【占位说明】靠近并按 E 开始一对一对话。");
            _qTarget.Inspected += OnInspectableUsed;
            AddNameMarker(_qStudentRoot, "Q");
        }

        /// <summary>
        /// N, the substitute teacher. She enters through the staff door in the blackboard wall and
        /// stands behind the podium, so the opening camera can find her the moment the player stands up:
        /// Q is in front, N is at the back, and the room is populated at two depths.
        ///
        /// Her start is the first point of the layout's <c>teacher.entryPath</c>, so the blocking is
        /// data. If the layout has no path, this throws instead of placing her somewhere arbitrary.
        /// </summary>
        private void CreateTeacherN()
        {
            if (_layout == null || _layout.teacher == null || _layout.teacher.entryPath.Length == 0)
            {
                throw new InvalidOperationException("The classroom layout has no teacher entry path.");
            }

            TeacherPlacement blocking = _layout.teacher;
            Vector3 start = new Vector3(blocking.entryPath[0].x, 0f, blocking.entryPath[0].y);
            _teacherMark = new Vector3(blocking.stand.x, 0f, blocking.stand.y);
            _teacherYaw = blocking.standYaw;

            // Face along the path, not at the mark: she walks on screen before she turns.
            Vector3 facing = _teacherMark - start;
            facing.y = 0f;
            float startYaw = facing.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(facing.normalized, Vector3.up).eulerAngles.y
                : _teacherYaw;

            _teacherFigure = SkinnedCharacterBuilder.Create(
                "N",
                transform,
                start,
                startYaw,
                HumanoidProportions.TeacherN(),
                FigureRole.TeacherN,
                _surfaces.CreateCharacterSkin(FigureRole.TeacherN));

            _teacherRoot = _teacherFigure.Root;
            _teacherAnimator = _teacherRoot.gameObject.AddComponent<HumanoidAnimator>();
            _teacherAnimator.Initialize(_teacherFigure);
            _teacherFace = BindFaceDriver(_teacherRoot.gameObject, _teacherFigure, FigureRole.TeacherN, _teacherFace);
            _teacherIdleClip = HumanoidClips.TeacherAtPodiumIdle();
            _teacherWalkClip = HumanoidClips.Walk(HumanoidGaits.Teacher(), HumanoidProportions.TeacherN());

            // Same rule as her idle: a gait that does not fit this skeleton is a data error, and it is
            // caught here rather than three seconds into the opening.
            if (!_teacherWalkClip.Validate(_teacherFigure.Skeleton, out string teacherWalkError))
            {
                throw new InvalidOperationException("Teacher walk does not fit the skeleton: " + teacherWalkError);
            }
            if (!_teacherIdleClip.Validate(_teacherFigure.Skeleton, out string teacherClipError))
            {
                throw new InvalidOperationException("N's podium clip does not fit her skeleton: " + teacherClipError);
            }

            CreateTeacherInteraction();
        }

        /// <summary>
        /// B, standing at the front of the room for the whole game, present only while the imagining is
        /// open.
        ///
        /// She is built at startup and hidden, rather than built when the scene begins, because building a
        /// skinned mesh mid-conversation would stall the frame the player is reading. Hiding is a
        /// renderer toggle; the bones keep their pose.
        ///
        /// The distortion is deliberate and is the point of her: she is not a person in the room, she is
        /// what the protagonist's imagination made out of Q's description, and it made her wrong. Three
        /// things carry that, all of them cheap to undo if the owner wants her sober:
        ///
        ///   1. a second copy of her, half a metre to the left and slightly smaller, rendered as a
        ///      ghost. A remembered figure is never exactly where you put it.
        ///   2. her scale is not quite uniform: 4% taller than the table says, 6% narrower, so she is
        ///      stretched. Nothing about her should pass a measurement.
        ///   3. she faces the room but is turned 18 degrees off the protagonist, because the imagination
        ///      is not sure which seat he is in.
        ///
        /// She is given no animator: the imagining does not move her. A figure that never shifts its
        /// weight is the most dreamlike thing in the scene, and it costs nothing.
        /// </summary>
        private void CreateImaginedTeacherB()
        {
            // In front of the podium, facing the class. Off the layout's teacher path on purpose: this is
            // not the woman who walks in, it is a figure standing where a teacher stands.
            Vector3 mark = new Vector3(_layout != null && _layout.podium != null ? _layout.podium.positionX : 0f, 0f, 2.4f);
            const float yaw = 180f;
            const float skewYaw = 18f;

            _imaginedTeacherB = SkinnedCharacterBuilder.Create(
                "B (imagined)",
                transform,
                mark,
                yaw + skewYaw,
                HumanoidProportions.TeacherB(),
                FigureRole.TeacherB,
                _surfaces.CreateCharacterSkin(FigureRole.TeacherB));

            _imaginedTeacherRoot = _imaginedTeacherB.Root;
            _imaginedFace = BindFaceDriver(_imaginedTeacherB.Root.gameObject, _imaginedTeacherB,
                FigureRole.TeacherB, _imaginedFace);

            // The stretch: taller, narrower, and a little deeper than she should be. Applied to the
            // figure's own transform so the mesh and the bones agree and the skinning stays valid.
            Transform figure = _imaginedTeacherRoot.Find("Figure");
            if (figure != null) figure.localScale = new Vector3(0.94f, 1.04f, 1.02f);

            // The ghost: the same geometry, a second renderer, offset and smaller. A copy rather than a
            // second build, so there is one mesh and one skeleton and no chance of the two drifting.
            _imaginedTeacherGhost = SkinnedCharacterBuilder.Create(
                "B (afterimage)",
                transform,
                mark + new Vector3(-0.48f, 0f, -0.30f),
                yaw + skewYaw - 7f,
                HumanoidProportions.TeacherB(),
                FigureRole.TeacherB,
                _surfaces.CreateCharacterSkin(FigureRole.TeacherB));
            Transform ghostFigure = _imaginedTeacherGhost.Root.Find("Figure");
            if (ghostFigure != null) ghostFigure.localScale = new Vector3(0.90f, 0.97f, 0.90f);

            SetImaginedTeacherVisible(false);
        }

        /// <summary>
        /// Shows or hides B. The afterimage fades with her, because it is the same thought.
        /// </summary>
        private void SetImaginedTeacherVisible(bool visible)
        {
            if (_imaginedTeacherRoot != null) _imaginedTeacherRoot.gameObject.SetActive(visible);
            if (_imaginedTeacherGhost != null) _imaginedTeacherGhost.Root.gameObject.SetActive(visible);
        }

        /// <summary>
        /// The three scripts the panel can play, in the order the slice reaches them. The title is part
        /// of the scene, not of the script, because the panel is one panel.
        /// </summary>
        private static string TitleFor(QuizScene scene)
        {
            switch (scene)
            {
                case QuizScene.ImaginedBiologyTeacher: return "想象 · 生物老师";
                case QuizScene.TeacherFirstClass: return "序章 · 代课老师";
                case QuizScene.TeacherRevisit: return "N 老师";
                default: return "序章 · 教室";
            }
        }

        /// <summary>
        /// Which conversation is due. The prologue plays once and belongs to Q; after it, N's first
        /// class plays once; after that she only has the short revisit. All three share the one
        /// StoryState, so the flags survive a save.
        /// </summary>
        private QuizScene ResolveScene()
        {
            if (!_openingFinished) return QuizScene.ClassroomOpening;
            if (!_storyState.IsSet(StoryNamespace.Recollection, "n_first_class_heard")) return QuizScene.TeacherFirstClass;
            return QuizScene.TeacherRevisit;
        }

        private DialogueRunner RunnerFor(QuizScene scene)
        {
            switch (scene)
            {
                case QuizScene.ImaginedBiologyTeacher: return _imaginationRunner;
                case QuizScene.TeacherFirstClass: return _teacherRunner;
                case QuizScene.TeacherRevisit: return _teacherRevisitRunner;
                default: return _openingRunner;
            }
        }

        /// <summary>
        /// Points the panel at one script and opens it. Every way into a conversation goes through
        /// here, so the title, the runner and the end-of-scene bookkeeping cannot drift apart.
        /// </summary>
        private void BeginDialogue(DialoguePresenter presenter, QuizScene scene)
        {
            _activeScene = scene;
            presenter.SetRunner(RunnerFor(scene));
            presenter.SetTitle(TitleFor(scene));

            // Staging is subscribed once, not per scene: the table below decides which beats belong to
            // which node, so a node in another script with the same id would simply not match.
            presenter.NodeShown -= OnDialogueNodeShown;
            presenter.NodeShown += OnDialogueNodeShown;

            // She exists only while the imagining is open. Before the first node is shown and after the
            // last, the front of the room has nobody at it.
            SetImaginedTeacherVisible(scene == QuizScene.ImaginedBiologyTeacher);

            presenter.Begin();
        }

        /// <summary>
        /// Stages one beat per authored node, without touching a word of the text.
        ///
        /// The prologue is one conversation in a room that is otherwise idle, so before this the only
        /// thing moving during it was the dialogue panel. Each entry answers "who is being talked to,
        /// and where are they looking" for one node: Q turns to face the protagonist when addressed, and
        /// turns away to the board for the lines where he is reciting the story of the zero rather than
        /// speaking to a person. The protagonist's own head belongs to the player and is never taken
        /// over, and N is on a fixed path in from the corridor, so she has no beats here.
        ///
        /// This is a table and not logic on purpose. If a node id is reworded or dropped, its beat
        /// silently stops happening --- a missing gesture, never a broken conversation.
        /// </summary>
        private void OnDialogueNodeShown(string nodeId)
        {
            // Every face hears every node: the speaker gets a jaw envelope and the listener turns its eyes
            // toward whoever has the floor. This runs before the scene guard below because the guard belongs
            // to Q's body beats, and a face does not stop because a beat is not scheduled.
            ForwardNodeToFaces(nodeId);

            if (_activeScene != QuizScene.ClassroomOpening) return;
            if (_qAnimator == null || _qIdleClip == null) return;

            HumanoidClip beat;
            switch (nodeId)
            {
                // He opens the conversation, so he is already turning to the protagonist.
                case "q_1":
                    beat = _qTurnClip;
                    break;

                // The authored line says Q looks at the set square. Nothing performed it before.
                case "q_who_look":
                    beat = _qGlanceClip;
                    break;

                // The recitation nodes: eyes leave the protagonist and go to the board.
                case "q_zero":
                case "q_blank_1":
                case "q_absent_1":
                    beat = _qAwayClip;
                    break;

                // The questions are over; he goes back to being an ordinary student facing front.
                case "q_exam_end":
                    beat = _qIdleClip;
                    break;

                default:
                    return;
            }

            if (beat != null) _qAnimator.Play(beat);
        }

        /// <summary>
        /// Hands the current line to every face in the scene. Null-safe and table-free on purpose: a figure that
        /// has not been built yet (N's scene runs without Q, the curtain runs without anybody) must not
        /// make a line of dialogue throw, and the failure mode of a missing driver is a still face rather
        /// than a crash.
        /// </summary>
        private void ForwardNodeToFaces(string nodeId)
        {
            int characters = CurrentDialogueLineLength();
            string speaker = _dialoguePresenter != null ? _dialoguePresenter.CurrentSpeaker : string.Empty;
            _protagonistFace?.NotifyLine(speaker, characters);
            _qFace?.NotifyLine(speaker, characters);
            _teacherFace?.NotifyLine(speaker, characters);
            _imaginedFace?.NotifyLine(speaker, characters);
        }

        /// <summary>
        /// The length of the line being shown, or 0 when nothing is on screen. A profile falls back to its
        /// authored cadence when it gets 0, which is what happens in N's scene until the presenter exposes
        /// the node text here.
        /// </summary>
        private int CurrentDialogueLineLength()
        {
            if (_dialoguePresenter == null) return 0;
            return _dialoguePresenter.CurrentLineLength;
        }

        /// <summary>
        /// Puts a face on a figure, once. Kept as a method because four figures do the same three lines and
        /// a fourth copy of "forgot to unsubscribe" is how a scene ends up with two drivers blinking at
        /// each other on the same bones.
        /// </summary>
        private static HumanoidFaceDriver BindFaceDriver(GameObject owner, SkinnedFigure figure, FigureRole role,
                                                         HumanoidFaceDriver existing)
        {
            if (owner == null || figure == null) return existing;

            HumanoidFaceDriver driver = owner.GetComponent<HumanoidFaceDriver>();
            if (driver == null) driver = owner.AddComponent<HumanoidFaceDriver>();
            driver.Configure(figure, HumanoidFaceClip.Profile.ForRole(role));
            return driver;
        }

        /// <summary>
        /// How far Q has to turn, in degrees, to face the set square from where he comes to a stop.
        /// Negative is to his right. Derived from the two objects rather than typed, so moving either
        /// the prop or his mark cannot leave him staring at the wrong piece of the room.
        /// </summary>
        private float SetSquareYawFromQ()
        {
            // His facing at the moment the line is spoken is the one AnimateQApproach leaves him with:
            // he turns to face the protagonist as he arrives. Using his creation yaw here instead is a
            // 20-degree error that reads as him looking past the thing the line names.
            Vector3 toPlayer = ProtagonistStandingPosition - QDestination;
            toPlayer.y = 0f;
            float approachYaw = Mathf.Atan2(toPlayer.x, toPlayer.z) * Mathf.Rad2Deg;

            Vector3 square = _layout != null ? ClassroomBuilder.SetSquareRestPosition(_layout) : SetSquarePosition;
            Vector3 toTarget = square - QDestination;
            float targetYaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;

            return Mathf.DeltaAngle(approachYaw, targetYaw);
        }

        /// <summary>
        /// Hands Q back to the idle loop after a beat finishes, so the room never freezes on a pose.
        /// Wired once at construction: the beats are shorter than the nodes, so the return always
        /// happens while the player is still reading.
        /// </summary>
        private void HandleQBeatFinished(HumanoidClip clip)
        {
            if (clip == null || _qAnimator == null || _qIdleClip == null) return;
            if (clip == _qIdleClip) return;
            _qAnimator.Play(_qIdleClip);
        }

        private void HandleDialogueEnded()
        {
            // ResumeWorldAfterDialogue also re-enables movement, which puts the player back in control;
            // without it the panel closing would leave the room frozen (world time is still zero).
            ResumeWorldAfterDialogue();

            // Experience for finishing a scene is paid once per scene; a revisit that ends pays nothing more.
            int levelBeforeScene = _progression.Level;
            ExperienceAward sceneAward = _progression.AwardExperience("scene:" + _activeScene, _rules.Progression.XpPerScene);
            if (sceneAward.WasAwarded)
            {
                string notice = $"经验 +{sceneAward.Gained} · 本场结束。" + LevelUpNotice(levelBeforeScene);
                ShowTemporaryPrompt(notice);
            }

            // The imagining is over: the front of the room empties.
            if (_activeScene == QuizScene.ImaginedBiologyTeacher) SetImaginedTeacherVisible(false);

            switch (_activeScene)
            {
                case QuizScene.ClassroomOpening:
                    _openingFinished = true;
                    _storyState.Set(StoryNamespace.Objective, "opening_finished");

                    // Straight into what he imagined. It is not a separate place or a cut: Q is
                    // mid-sentence when the prologue ends, and the description of B is what the player
                    // has just been handed, so the imagining has to follow immediately or the beat is
                    // lost. No input is needed from the player to get there.
                    BeginDialogue(_dialoguePresenter, QuizScene.ImaginedBiologyTeacher);
                    break;

                case QuizScene.ImaginedBiologyTeacher:
                    // The ledger has been holding insight throughout the scene; this is where it
                    // becomes attribute points. Granted once, at the end, so the sheet does not change
                    // under the player mid-conversation.
                    int gained = _insight != null ? _insight.GrantEarnedPoints(_characterBuild) : 0;
                    if (gained > 0)
                    {
                        _storyState.Set(StoryNamespace.Recollection, "b_insight_paid_out");
                    }

                    break;

                default:
                    _storyState.Set(StoryNamespace.Recollection, "n_first_class_heard");
                    break;
            }
        }

        /// <summary>
        /// She is only there once she has walked in. Before that the figure is standing in the doorway
        /// with its trigger off, which is what stops the player from interacting with a person who has
        /// not arrived. Driven by the objective flag the walk-in sets, not by a boolean, so a save that
        /// recorded "teacher_arrived" restores a room with a teacher standing in it.
        /// </summary>
        /// <summary>
        /// Every flag change is a chance for the room to be wrong: a save that was loaded, or her
        /// walk-in finishing, sets "teacher_arrived" and nobody had told the trigger. Wiring the event
        /// means presence follows the flag wherever it is written, instead of each writer remembering
        /// to call RefreshTeacherPresence.
        /// </summary>
        private void OnStoryFlagChanged(StoryFlagChange change)
        {
            if (change.Namespace != StoryNamespace.Objective) return;
            if (change.Flag != TeacherArrivedFlag) return;

            RefreshTeacherPresence();
        }

        private void RefreshTeacherPresence()
        {
            if (_teacherTarget == null) return;

            bool arrived = _storyState != null && _storyState.IsSet(StoryNamespace.Objective, TeacherArrivedFlag);
            if (arrived && !_teacherTarget.enabled) _teacherTarget.enabled = true;
            if (!arrived && _teacherTarget.enabled) _teacherTarget.enabled = false;
        }

        /// <summary>
        /// The teacher is a person, not a prop: a trigger on her root so that walking up to her and
        /// pressing E starts her scene, the same way Q's conversation is started.
        /// </summary>
        private void CreateTeacherInteraction()
        {
            CapsuleCollider reach = _teacherRoot.gameObject.AddComponent<CapsuleCollider>();
            reach.isTrigger = true;
            reach.center = new Vector3(0f, 0.82f, 0f);
            reach.radius = 0.45f;
            reach.height = 1.64f;

            _teacherTarget = _teacherRoot.gameObject.AddComponent<Inspectable>();
            _teacherTarget.Configure(
                "teacher_n",
                "N 老师",
                "【占位】代课的生物老师。她站在讲台后面，手上是还没改完的卷子。");
            _teacherTarget.Inspected += OnInspectableUsed;
            RefreshTeacherPresence();
        }

        private void CreatePlayerAndCamera()
        {
            GameObject player = new GameObject("Player Placeholder");
            player.transform.position = new Vector3(0f, 1f, 0f);
            _playerCharacterController = player.AddComponent<CharacterController>();
            _playerCharacterController.height = 2f;
            _playerCharacterController.radius = 0.42f;
            _playerCharacterController.center = Vector3.zero;
            // The controller is a 2 m capsule centred on its transform, so the figure hangs one metre
            // below the pivot; its own origin is at the feet.
            _protagonist = SkinnedCharacterBuilder.Create(
                "Protagonist",
                player.transform,
                new Vector3(0f, -1f, 0f),
                0f,
                HumanoidProportions.Protagonist(),
                FigureRole.Protagonist,
                _surfaces.CreateCharacterSkin(FigureRole.Protagonist));
            _protagonistAnimator = player.AddComponent<HumanoidAnimator>();
            _protagonistAnimator.Initialize(_protagonist);
            _protagonistFace = BindFaceDriver(player, _protagonist, FigureRole.Protagonist, _protagonistFace);

            _wakeClip = HumanoidClips.WakeFromDesk();
            _idleClip = HumanoidClips.StandingIdle();
            _idleLeftClip = HumanoidClips.StandingIdleLeft();
            _idleRightClip = HumanoidClips.StandingIdleRight();
            _qIdleClip = HumanoidClips.ClassmateIdle();
            _qTurnClip = HumanoidClips.ClassmateTurnBeat();
            _qAwayClip = HumanoidClips.ClassmateAwayBeat();
            _qGlanceClip = HumanoidClips.ClassmateGlanceBeat(SetSquareYawFromQ());
            _qWalkClip = HumanoidClips.Walk(HumanoidGaits.Classmate(), HumanoidProportions.Classmate());

            // The protagonist's own walk, from his own gait. Until now he had none: the body moved and the
            // figure stayed on StandingIdle, which is the single reason the room felt like a prop being
            // dragged rather than a person crossing it.
            _protagonistWalkClip = HumanoidClips.Walk(HumanoidGaits.Protagonist(), HumanoidProportions.Protagonist());
            _protagonistWalkLeftClip = HumanoidClips.WalkLeft(HumanoidGaits.Protagonist(), HumanoidProportions.Protagonist());
            _protagonistWalkRightClip = HumanoidClips.WalkRight(HumanoidGaits.Protagonist(), HumanoidProportions.Protagonist());

            // Every clip is checked, not the first one that fails: the `||` chain this replaced left
            // the later out-parameters unassigned, and C# refuses to read an out variable a short
            // circuit skipped (CS0165). One loop over the clips, and the error names the clip that
            // broke, which is what you want when a bone name is wrong.
            HumanoidClip[] clips = { _wakeClip, _idleClip, _idleLeftClip, _idleRightClip, _qIdleClip, _qTurnClip, _qAwayClip, _qGlanceClip, _qWalkClip, _protagonistWalkClip, _protagonistWalkLeftClip, _protagonistWalkRightClip };
            foreach (HumanoidClip clip in clips)
            {
                if (clip == null)
                {
                    throw new InvalidOperationException("A staging clip failed to build; check HumanoidClips.");
                }

                if (!clip.Validate(_protagonist.Skeleton, out string clipError))
                {
                    throw new InvalidOperationException("Animation clip does not fit the skeleton: " + clipError);
                }
            }

            // The fall clips are only ever built inside the curtain scene, which means a wrong bone name
            // would not show up until the player had already stepped through the wall. Build and check
            // them here instead, at startup, with the drop the layout actually has.
            float drop = CurtainFallRules.DropMetres(_layout);
            HumanoidClip fallClip = HumanoidClips.FallFromTheCurtain(drop);
            HumanoidClip crashClip = HumanoidClips.CrashLanding(drop);

            // Same rule as above: no `||` between two out-parameter calls.
            foreach (HumanoidClip clip in new[] { fallClip, crashClip })
            {
                if (clip == null)
                {
                    throw new InvalidOperationException("A curtain fall clip failed to build; check HumanoidClips.");
                }

                if (!clip.Validate(_protagonist.Skeleton, out string clipError))
                {
                    throw new InvalidOperationException("Curtain fall clip does not fit the skeleton: " + clipError);
                }
            }
            _playerMovement = player.AddComponent<PlayerMovement>();
            _playerMovement.InputEnabled = false;

            // One place decides how fast the protagonist crosses the room, and it is the gait: the walk
            // clip's tempo is measured against the same number, so stride, cadence and speed cannot drift
            // apart and leave the feet sliding. tools/gait_check.py is what keeps that true.
            HumanoidGait protagonistGait = HumanoidGaits.Protagonist();
            _playerMovement.ConfigureSpeed(protagonistGait.speedMetresPerSecond);

            // The walk rides on the measured ground speed, so a slower walk up to the podium and a quicker
            // one across the room both plant their feet. Idle is the fallback clip when the body stops.
            _playerGait = player.AddComponent<GaitPlayer>();
            _playerGait.Configure(
                _protagonistAnimator,
                _playerMovement,
                _protagonistWalkClip,
                _idleClip,
                protagonistGait.GroundSpeed(HumanoidProportions.Protagonist().LegLength),
                _protagonistWalkLeftClip,
                _protagonistWalkRightClip,
                _idleLeftClip,
                _idleRightClip);
            _playerInteractor = player.AddComponent<PlayerInteractor>();
            _playerInteractor.enabled = false;

            Camera prototypeCamera = Camera.main;
            if (prototypeCamera == null)
            {
                throw new InvalidOperationException("The prototype scene must contain a camera tagged MainCamera.");
            }

            FollowCamera followCamera = prototypeCamera.GetComponent<FollowCamera>();
            if (followCamera == null) followCamera = prototypeCamera.gameObject.AddComponent<FollowCamera>();
            followCamera.SetTarget(player.transform);

            // The camera route's room constraint: with the authored 4.2 m follow offset, the wake
            // position (z = -0.75) would hang the camera at z = -4.95 — outside the curtain line.
            // Handing the finished interior bounds over keeps the follow camera (the free-roam main
            // route) inside the room for every frame the player is in it, and releases it for the
            // curtain fall, where the player leaves the room on purpose.
            if (_layout != null && _layout.room != null)
            {
                RoomDimensions room = _layout.room;
                Bounds interior = new Bounds(
                    new Vector3(0f, room.height * 0.5f, room.centerZ),
                    new Vector3(room.width, room.height, room.depth));
                followCamera.ConfigureRoomBounds(interior);
            }

            // The portrait camera lives on the same object and owns it only while a panel is open, so
            // the follow camera keeps being the thing that decides where the player is looking.
            _shotCamera = prototypeCamera.GetComponent<DialogueShotCamera>();
            if (_shotCamera == null) _shotCamera = prototypeCamera.gameObject.AddComponent<DialogueShotCamera>();
            _shotCamera.Configure(followCamera);

            // The exploration shots share this camera and the same hand-off: the follow camera is switched
            // off while a shot holds the room, so the two never both write the transform. Cuts stay refused
            // until the player has been given control, which is why AllowCuts starts false.
            _fixedShots = prototypeCamera.GetComponent<FixedShotDirector>();
            if (_fixedShots == null) _fixedShots = prototypeCamera.gameObject.AddComponent<FixedShotDirector>();
            _fixedShots.Configure(followCamera, _layout, player.transform);
        }

        /// <summary>
        /// Where the bag’s trigger sits, in the player’s local frame.
        ///
        /// The figure hangs 1 m below the capsule’s centre (see <c>CreatePlayerAndCamera</c>), and the
        /// canvas sack is authored around <see cref="SkinnedFigureFactory.BagHandleRestPosition"/>, so the
        /// one honest way to place this volume is to ask the model where its own bag is and shift by the
        /// pivot. Typed numbers here were 12 cm off on the first try, which is more than the bag is wide.
        /// </summary>
        private static Vector3 BagVolumeLocalPosition()
        {
            HumanoidProportions p = HumanoidProportions.Protagonist();
            Vector3 handle = SkinnedFigureFactory.BagHandleRestPosition(p);
            return new Vector3(handle.x, handle.y - p.headLength * 0.62f - 1f, handle.z - p.chestDepth * 0.10f);
        }

        /// <summary>
        /// An inspectable that is a volume rather than an object.
        ///
        /// The props this slice shows are parts of other meshes — a bag worn by a character, a ruler
        /// leaning on a lectern — and a second renderer on top of them is how you get a cube inside a
        /// backpack. So the interaction is a trigger box and nothing else, and where a parent is given it
        /// is parented, so the reach moves with the thing it reaches for.
        /// </summary>
        private void CreateInspectableVolume(string id, string displayName, string description, Transform parent,
                                              Vector3 position, Vector3 size)
        {
            GameObject volume = new GameObject(displayName);
            if (parent != null) volume.transform.SetParent(parent, false);

            if (parent != null) volume.transform.localPosition = position;
            else volume.transform.position = position;

            BoxCollider trigger = volume.AddComponent<BoxCollider>();
            trigger.size = size;
            trigger.isTrigger = true;

            volume.SetActive(false);
            Inspectable inspectable = volume.AddComponent<Inspectable>();
            inspectable.Configure(id, displayName, description);
            inspectable.Inspected += OnInspectableUsed;
            volume.SetActive(true);
        }

        /// <summary>
        /// The old shape-drawing overload, kept for a prop that has no geometry of its own yet. Every use
        /// of it should be listed in docs/CLASSROOM_ART.md's placeholder table; if it is not, it is a prop
        /// nobody decided to draw.
        /// </summary>
        private void CreateInspectable(string id, string displayName, string description, PrimitiveType primitiveType, Vector3 position, Vector3 scale, Material material)
        {
            GameObject prop = GameObject.CreatePrimitive(primitiveType);
            prop.transform.position = position;
            prop.transform.localScale = scale;
            prop.GetComponent<Renderer>().sharedMaterial = material;
            Collider collider = prop.GetComponent<Collider>();
            collider.isTrigger = true;

            prop.SetActive(false);
            prop.name = displayName;
            Inspectable inspectable = prop.AddComponent<Inspectable>();
            inspectable.Configure(id, displayName, description);
            inspectable.Inspected += OnInspectableUsed;
            prop.SetActive(true);
        }

        private IEnumerator PlayClassroomOpening()
        {
            if (_qStudentRoot == null || _playerCharacterController == null)
            {
                throw new InvalidOperationException("The classroom opening sequence requires both the player and Q.");
            }

            if (_protagonist == null || _protagonistAnimator == null || _wakeClip == null)
            {
                throw new InvalidOperationException("The classroom opening sequence requires the skinned protagonist and its wake clip.");
            }

            Transform player = _playerCharacterController.transform;

            // The figure's origin is at its feet, so the player transform is placed where the standing
            // figure should end up; the clip's own root offset does the crouching and the lie-down. The
            // wake desk is at z = 0.5, so the figure stands just in front of it and reaches back.
            Vector3 standingPosition = ProtagonistStandingPosition;
            Vector3 qDestination = QDestination;
            Vector3 facingQ = qDestination - standingPosition;
            facingQ.y = 0f;
            Quaternion standingRotation = Quaternion.LookRotation(facingQ.normalized, Vector3.up);

            // While the clip plays, the character controller is off and the figure is driven by the
            // clip; the crouch comes from the pose's root offset, not from moving the collider.
            player.SetPositionAndRotation(standingPosition, standingRotation);
            _protagonistAnimator.Play(_wakeClip);

            if (_qAnimator != null && _qIdleClip != null) _qAnimator.Play(_qIdleClip);

            // The substitute comes in while the protagonist is still face-down on the desk. Nobody
            // announces her, which is the point: by the time the player can look up, the room already
            // has an adult in it.
            Coroutine teacherEntry = StartCoroutine(AnimateTeacherEntry());

            // Q walks over while the protagonist is still getting up: the two beats overlap, which is
            // what makes the room feel occupied instead of staged.
            const float qDelay = 1.15f;
            yield return new WaitForSecondsRealtime(qDelay);
            yield return AnimateQApproach(_qStudentRoot, new Vector3(qDestination.x, 0f, qDestination.z), player.position, 1.8f);

            // Wait out the rest of the clip by the clip's own clock, so changing a key time cannot
            // desynchronise the sequence from the animation.
            while (_protagonistAnimator.IsPlaying && _protagonistAnimator.CurrentClip == _wakeClip)
            {
                yield return null;
            }

            _protagonistAnimator.Play(_idleClip);

            // The opening dialogue carries the first lines, so the walk-in has to be finished before
            // it starts: nobody should read a classroom beat over a teacher frozen mid-stride.
            yield return teacherEntry;

            _openingSequenceActive = false;
            BeginDialogue(_dialoguePresenter, QuizScene.ClassroomOpening);
        }

        /// <summary>
        /// Walks N along the layout's entry path and turns her to face the room. One transform owns the
        /// path and the walk clip owns the legs; the head is tilted down a few degrees at each corner so
        /// the walk reads as someone finding her way rather than a slide along a spline.
        /// </summary>
        private IEnumerator AnimateTeacherEntry()
        {
            if (_teacherRoot == null || _layout == null || _layout.teacher == null) yield break;

            TeacherPlacement blocking = _layout.teacher;
            HumanoidGait teacherGait = HumanoidGaits.Teacher();
            HumanoidClip walk = _teacherWalkClip;
            if (_teacherAnimator != null) _teacherAnimator.Play(walk, 0f);

            Vector2[] path = blocking.entryPath;
            float seconds = Mathf.Max(0.5f, blocking.entrySeconds);

            for (int i = 1; i < path.Length; i++)
            {
                Vector3 from = new Vector3(path[i - 1].x, 0f, path[i - 1].y);
                Vector3 to = new Vector3(path[i].x, 0f, path[i].y);
                float legLength = Vector3.Distance(from, to);
                float legSeconds = seconds * legLength / Mathf.Max(0.001f, PathLength(path));

                Vector3 direction = to - from;
                direction.y = 0f;
                if (direction.sqrMagnitude > 0.0001f)
                {
                    // Turn into the corner before walking it: a teacher who uses the room's geometry.
                    Quaternion target = Quaternion.LookRotation(direction.normalized, Vector3.up);
                    float turn = 0f;
                    const float turnSeconds = 0.35f;
                    Quaternion startRotation = _teacherRoot.rotation;
                    while (turn < turnSeconds)
                    {
                        turn += Time.unscaledDeltaTime;
                        _teacherRoot.rotation = Quaternion.Slerp(startRotation, target, Mathf.SmoothStep(0f, 1f, turn / turnSeconds));
                        yield return null;
                    }

                    _teacherRoot.rotation = target;
                }

                // Her legs are driven by the walk's own tempo for this leg of the path: the coroutine owns
                // the ground covered, so the clip has to be told how fast that ground is going by.
                float legSpeed = legLength / Mathf.Max(0.001f, legSeconds);
                float legElapsed = 0f;
                while (legElapsed < legSeconds)
                {
                    float t = Mathf.Clamp01(legElapsed / legSeconds);
                    _teacherRoot.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t));
                    if (_teacherAnimator != null)
                    {
                        _teacherAnimator.TimeScale = Mathf.Clamp(legSpeed / teacherGait.GroundSpeed(HumanoidProportions.TeacherN().LegLength), 0.5f, 2f);
                    }
                    legElapsed += Time.unscaledDeltaTime;
                    yield return null;
                }

                _teacherRoot.position = to;
            }

            // She stops, turns to the room, and only then lets go of the walk clip.
            Quaternion facing = Quaternion.Euler(0f, _teacherYaw, 0f);
            Quaternion walkRotation = _teacherRoot.rotation;
            float settle = 0f;
            const float settleSeconds = 0.45f;
            while (settle < settleSeconds)
            {
                settle += Time.unscaledDeltaTime;
                _teacherRoot.rotation = Quaternion.Slerp(walkRotation, facing, Mathf.SmoothStep(0f, 1f, settle / settleSeconds));
                yield return null;
            }

            _teacherRoot.SetPositionAndRotation(_teacherMark, facing);
            if (_teacherAnimator != null)
            {
                _teacherAnimator.TimeScale = 1f;
                _teacherAnimator.Play(_teacherIdleClip);
                // The podium pose lifts her hips 12 mm; capture the mark as her base so the offset is
                // measured from the floor, not from the middle of the walk.
                _teacherAnimator.CaptureBaseHeight();
            }

            _storyState.Set(StoryNamespace.Objective, TeacherArrivedFlag);
        }

        private static float PathLength(Vector2[] path)
        {
            float total = 0f;
            for (int i = 1; i < path.Length; i++) total += Vector2.Distance(path[i - 1], path[i]);
            return total;
        }

        /// <summary>
        /// Walks Q to their mark before the conversation. The legs are driven by the walk clip on Q's
        /// own animator; this coroutine only owns the root path, which is exactly the split a skinned
        /// character wants (clip = pose, code = locomotion).
        /// </summary>
        private IEnumerator AnimateQApproach(Transform q, Vector3 destination, Vector3 playerPosition, float duration)
        {
            if (q == null) yield break;

            Vector3 startPosition = q.position;
            Vector3 endPosition = q.parent != null ? q.parent.TransformPoint(destination) : destination;
            Vector3 facing = playerPosition - endPosition;
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.0001f) facing = Vector3.forward;

            Quaternion startRotation = q.rotation;
            Quaternion endRotation = Quaternion.LookRotation(facing.normalized, Vector3.up);

            if (_qAnimator != null) _qAnimator.Play(_qWalkClip, 0.15f);

            // The path is eased, so the speed is not constant, and neither is the tempo: this is a coarse
            // average over the whole approach rather than a per-frame measurement, which is enough at the
            // distance the opening is watched from and cheaper than wiring an animator to a derivative.
            float approachSpeed = Vector3.Distance(startPosition, endPosition) / Mathf.Max(0.001f, duration);
            if (_qAnimator != null)
            {
                _qAnimator.TimeScale = Mathf.Clamp(
                    approachSpeed / HumanoidGaits.Classmate().GroundSpeed(HumanoidProportions.Classmate().LegLength),
                    0.5f, 2f);
            }

            float elapsed = 0f;
            while (elapsed < duration)
            {
                float progress = Mathf.Clamp01(elapsed / duration);
                float eased = Mathf.SmoothStep(0f, 1f, progress);
                q.position = Vector3.Lerp(startPosition, endPosition, eased);
                q.rotation = Quaternion.Slerp(startRotation, endRotation, eased);

                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            q.SetPositionAndRotation(endPosition, endRotation);
            if (_qAnimator != null)
            {
                _qAnimator.TimeScale = 1f;
                _qAnimator.Play(_qIdleClip);
            }
        }

        /// <summary>
        /// The curtain is the slice's only branching scene, so it gets a trigger across the whole opening
        /// and its own component. The doorway is behind the curtain; the trigger is wide enough that the
        /// player finds it by walking at the missing wall, not by pixel-hunting a door handle.
        /// </summary>
        private void CreateCurtainInteraction(Canvas canvas)
        {
            // Called once the character sheet has resolved the build: CurtainScene resolves attribute
            // checks against it and throws on null, by design.
            if (_characterBuild == null) throw new InvalidOperationException("The curtain scene needs a character build.");
            WallOpening exit = Array.Find(_layout.doors, door => door.id == ClassroomBuilder.ExitDoorId);
            float exitX = _layout.room.MinX + exit.centerAlong;
            float z = _layout.room.MinZ - _layout.room.wallThickness * 0.5f;

            // Parented to the room, not the curtain: the curtain is lifted during the sequence, and a
            // trigger riding up with it would stop being where the player is standing.
            GameObject trigger = new GameObject("Curtain Trigger");
            trigger.transform.SetParent(_classroomRoot.transform, true);
            trigger.transform.position = new Vector3(exitX, 1.1f, z + 0.45f);

            BoxCollider collider = trigger.AddComponent<BoxCollider>();
            collider.size = new Vector3(exit.width + 1.4f, 2.2f, 1.1f);
            collider.isTrigger = true;

            Inspectable inspectable = trigger.AddComponent<Inspectable>();
            inspectable.Configure(CurtainScene.CurtainPropId, "幕布（前墙）", "【占位】一块从天花板垂到地面的幕布，后面没有墙。");
            inspectable.Inspected += OnInspectableUsed;

            _curtainScene = trigger.AddComponent<CurtainScene>();
            _curtainScene.Initialize(
                canvas,
                _characterBuild,
                _layout,
                _curtain,
                _protagonistAnimator,
                _idleClip,
                HandleCurtainTeleport,
                HandleCurtainFinished);
        }

        /// <summary>
        /// Hands the body to the fall. The transform is not moved here: the fall clip travels it, and the
        /// controller is switched off for the duration so gravity does not race the animation to the lid.
        /// </summary>
        private void HandleCurtainTeleport(Vector3? landing)
        {
            _playerMovement.InputEnabled = false;
            _playerInteractor.enabled = false;
            if (_playerCharacterController != null) _playerCharacterController.enabled = false;

            // The fall moves the body, and a shot's floor is measured against that body; cutting mid-drop
            // would frame the player from a corner they were never standing in.
            if (_fixedShots != null)
            {
                _fixedShots.AllowCuts = false;
                _fixedShots.End();
            }
        }

        /// <summary>
        /// Called when the fall card is dismissed. The controller is put back on the lid (the figure was
        /// moved by the fall, the controller was not), and the player only gets control back if they
        /// landed well: a crash landing is not something this slice lets you walk out of.
        /// </summary>
        private void HandleCurtainFinished(bool fell, Vector3 landing)
        {
            if (!fell) return;

            bool landedWell = _curtainScene != null && _curtainScene.LastOutcome == FallOutcome.LandedOnContainer;
            _storyState.Set(StoryNamespace.Objective, landedWell ? "fell_landed_on_container" : "fell_crashed_on_container");

            if (_playerCharacterController != null)
            {
                // Capsule is centred, so its pivot sits one metre above the lid; the figure rebase below
                // then keeps the feet on the same spot.
                Vector3 pivot = landing + Vector3.up * 1f;
                _playerCharacterController.transform.position = pivot;
                _playerCharacterController.enabled = true;
                if (_protagonistAnimator != null)
                {
                    _protagonistAnimator.CaptureBaseHeight();
                    _protagonistAnimator.PlaceAt(landing);
                }
            }

            if (landedWell)
            {
                _playerMovement.enabled = true;
                _playerMovement.InputEnabled = true;
                _playerInteractor.enabled = true;

                // Back on their feet, back inside the room's own framings. A crash landing keeps the camera
                // where the follow camera puts it, which is the flatter reading of the same bad news.
                if (_fixedShots != null) _fixedShots.AllowCuts = true;
                ApplyGamePreferences();
            }
        }

        private void OnInspectableUsed(Inspectable inspectable)
        {
            if (_curtainScene != null && inspectable.PropId == CurtainScene.CurtainPropId)
            {
                _curtainScene.Begin();
                return;
            }

            if (_qTarget != null && inspectable == _qTarget)
            {
                if (!_buildComplete)
                {
                    if (_characterSheet != null)
                    {
                        _characterSheet.SetInteractive(true);
                        _characterSheet.SetVisible(true);
                    }
                    return;
                }

                // Q's authored prologue plays once during the opening. After attributes are confirmed,
                // inspecting him again is a deliberate look, not a replay of already-heard dialogue.
                if (!_openingFinished) BeginDialogue(_dialoguePresenter, ResolveScene());
                else ShowInspection(inspectable, "Q 已经在背知识点了。（此阶段没有新的对话。）");
                return;
            }

            if (_teacherTarget != null && inspectable == _teacherTarget)
            {
                BeginDialogue(_dialoguePresenter, ResolveScene());
                return;
            }

            ShowInspection(inspectable, inspectable.DisplayName + "\n" + inspectable.Description);
        }

        /// <summary>
        /// Shows what the player sees when they examine something. The first examination of a prop pays a
        /// little experience. If the prop has a skill check bound in the rules, the check runs now: a pass
        /// reveals the hidden detail and writes its story flag, a failure shows only the ordinary text.
        /// Either way the result is stated, so the player can see which skill decided what they learned.
        /// </summary>
        private void ShowInspection(Inspectable inspectable, string baseText)
        {
            int levelBefore = _progression.Level;
            _progression.AwardExperience("inspect:" + inspectable.PropId, _rules.Progression.XpPerInspection);

            string text = baseText;
            float duration = 3.5f;
            InspectionRule rule = _rules.InspectionFor(inspectable.PropId);
            if (rule != null)
            {
                SkillCheckResult result = SkillCheckResolver.Resolve(_characterBuild, _progression, rule.CheckId);
                _progression.RecordCheck(result);

                string outcome;
                if (result.Passed)
                {
                    _storyState.Set(rule.RevealNamespace, rule.RevealFlag);
                    outcome = rule.RevealText;
                }
                else
                {
                    outcome = rule.FailText;
                }

                text = SkillCheckResolver.Describe(result) + "\n" + baseText + "\n" + outcome;
                duration = 7f;
            }

            text += LevelUpNotice(levelBefore);
            SetPrompt(text);
            _temporaryPromptUntil = Time.unscaledTime + duration;
        }

        /// <summary>A short line announcing levels gained since <paramref name="levelBefore"/>, or empty when none.</summary>
        private string LevelUpNotice(int levelBefore)
        {
            int gained = _progression.Level - levelBefore;
            if (gained <= 0) return string.Empty;

            int points = gained * _rules.Progression.SkillPointsPerLevel;
            return $"\n【升级】等级 {_progression.Level}，获得 {points} 点技能点（按 C 打开角色档案）。";
        }

        private static CharacterRules LoadCharacterRules()
        {
            TextAsset rulesAsset = Resources.Load<TextAsset>(CharacterRulesResourcePath);
            if (rulesAsset == null)
            {
                throw new InvalidOperationException(
                    $"Missing character rules '{CharacterRulesResourcePath}'. Check Assets/Resources/{CharacterRulesResourcePath}.json and its import status.");
            }

            return CharacterRules.FromJson(rulesAsset.text, CharacterRulesResourcePath);
        }

        /// <summary>The dossier opens only when the character is complete and nothing else holds the screen.</summary>
        private bool CanOpenDossier()
        {
            if (!_buildComplete || _openingSequenceActive) return false;
            if (_dialoguePresenter == null || _dialoguePresenter.IsActive) return false;
            if (CurtainSceneActive) return false;
            return _characterSheet == null || !_characterSheet.IsVisible;
        }

        /// <summary>The dossier takes the player's input while open and returns it when closed, unless another screen holds it.</summary>
        private void OnDossierVisibilityChanged(bool open)
        {
            if (open)
            {
                _playerMovement.InputEnabled = false;
                _playerInteractor.enabled = false;
                return;
            }

            if (_buildComplete && !_dialoguePresenter.IsActive && !CurtainSceneActive)
            {
                _playerMovement.InputEnabled = true;
                _playerInteractor.enabled = true;
            }
        }

        private static CharacterSheetText LoadSheetText()
        {
            TextAsset sheetAsset = Resources.Load<TextAsset>(SheetTextResourcePath);
            if (sheetAsset == null)
            {
                throw new InvalidOperationException(
                    $"Missing character sheet text '{SheetTextResourcePath}'. Check Assets/Resources/{SheetTextResourcePath}.json and its import status.");
            }

            return CharacterSheetText.FromJson(sheetAsset.text, SheetTextResourcePath);
        }

        private static InnerVoiceText LoadInnerVoiceText()
        {
            TextAsset innerVoiceAsset = Resources.Load<TextAsset>(InnerVoiceResourcePath);
            if (innerVoiceAsset == null)
            {
                throw new InvalidOperationException(
                    $"Missing inner voice text '{InnerVoiceResourcePath}'. Check Assets/Resources/{InnerVoiceResourcePath}.json and its import status.");
            }

            return InnerVoiceText.FromJson(innerVoiceAsset.text, InnerVoiceResourcePath);
        }

        private void HandleSaveLoadShortcuts()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;

            if (keyboard.f5Key.wasPressedThisFrame)
            {
                bool saved = SaveGame(_activeSlot, out string error);
                ShowTemporaryPrompt(saved ? "记录 " + _activeSlot.ToString("00") + " 已保存。" : "保存失败：" + error);
                return;
            }

            if (keyboard.f9Key.wasPressedThisFrame)
            {
                bool loaded = LoadGame(_activeSlot, out string error);
                ShowTemporaryPrompt(loaded
                    ? "记录 " + _activeSlot.ToString("00") + " 已读取；不恢复对白位置或历史。"
                    : "读取失败：" + error);
            }
        }

        /// <summary>Saves to a named front-end record slot using the validated snapshot writer.</summary>
        public bool SaveGame(int slot, out string error)
        {
            int index = GameSaveCatalog.ClampSlot(slot);
            bool saved = GameSaveCatalog.TrySave(index, _characterBuild, _storyState, _progression, _insight, out error);
            if (saved) _activeSlot = index;
            return saved;
        }

        /// <summary>
        /// Restores a named slot into the live models. This is the F9 path; the front end's own load
        /// buttons reload the scene with a launch request so animation and story state begin together.
        /// </summary>
        public bool LoadGame(int slot, out string error)
        {
            if (!GameSaveCatalog.TryLoad(slot, _characterBuild, _storyState, _progression, _insight, out error)) return false;
            _activeSlot = GameSaveCatalog.ClampSlot(slot);
            ApplyLoadedState();
            return true;
        }

        private bool TryRestoreStartupSave(int slot, out string error)
        {
            if (!GameSaveCatalog.TryLoad(slot, _characterBuild, _storyState, _progression, _insight, out error)) return false;
            // Refresh the views only. Handing control back happens at the end of Start, after the
            // curtain, the teacher's presence and the preference subscription all exist.
            if (_characterSheet != null) _characterSheet.RefreshFromModel();
            if (_dossier != null) _dossier.RefreshFromModel();
            _buildComplete = _characterBuild.IsComplete;
            if (_characterSheet != null) _characterSheet.SetVisible(!_buildComplete);
            return true;
        }

        private void ApplyLoadedState()
        {
            if (_characterSheet != null) _characterSheet.RefreshFromModel();
            if (_dossier != null) _dossier.RefreshFromModel();
            _buildComplete = _characterBuild.IsComplete;
            if (_characterSheet != null) _characterSheet.SetVisible(!_buildComplete);
            if (_buildComplete)
            {
                CompleteCharacterBuild();
            }
            else
            {
                _playerMovement.InputEnabled = false;
                _playerInteractor.enabled = false;
            }

            ApplyGamePreferences();
        }

        /// <summary>Applies live preferences to the dialogue panel and the authored exploration shots.</summary>
        public void ApplyGamePreferences()
        {
            if (_dialoguePresenter != null)
            {
                _dialoguePresenter.SetFontSize(GamePreferences.Current.dialogueFontSize);
            }

            if (_fixedShots == null) return;
            bool shotsAllowed = GamePreferences.Current.enableCameraCuts
                && _buildComplete
                && !_openingSequenceActive
                && !_worldPaused
                && !CurtainSceneActive;
            _fixedShots.AllowCuts = shotsAllowed;
        }

        private void ShowTemporaryPrompt(string message)
        {
            SetPrompt(message);
            if (_characterSheet != null) _characterSheet.SetFeedback(message);
            _saveLoadFeedbackActive = true;
            _temporaryPromptUntil = Time.unscaledTime + 3.5f;
        }

        /// <summary>True while the curtain scene is running; the scene's pause must respect it.</summary>
        private bool CurtainSceneActive => _curtainScene != null && _curtainScene.IsOpen;

        private void CompleteCharacterBuild()
        {
            _buildComplete = true;

            // On a fresh build the sheet was the first screen, so the classroom has not woken up yet:
            // start the opening now and let its dialogue hand over control through
            // ResumeWorldAfterDialogue. The branch below covers returns and save loads, where the
            // sequence has already run and enabling control is the whole step.
            if (!_openingStarted)
            {
                _openingStarted = true;
                _openingSequenceActive = true;
                StartCoroutine(PlayClassroomOpening());
                return;
            }

            _playerCharacterController.enabled = true;
            _playerMovement.enabled = true;
            _playerMovement.InputEnabled = true;
            _playerInteractor.enabled = true;

            // The authored framings start with the player's own control, not before it: through the opening
            // sequence the body is moved by clips, and a cut under it would read as a bug in the camera.
            if (_fixedShots != null) _fixedShots.AllowCuts = true;
            ApplyGamePreferences();
        }

        private void PauseWorldForDialogue()
        {
            if (_worldPaused || CurtainSceneActive) return;
            _worldPaused = true;
            GamePauseController.Hold(GamePauseController.DialogueReason);

            // Whoever saves the field of view has to be the one restoring it. Handing the camera to the
            // portrait while a fixed shot still holds it would have the director put the room's lens back
            // over the top of the portrait, so the shot is closed first and cuts are refused until the
            // panel is gone.
            if (_fixedShots != null)
            {
                _fixedShots.AllowCuts = false;
                _fixedShots.End();
            }
            _playerMovement.InputEnabled = false;
            _playerInteractor.enabled = false;

            // Framing is part of the pause, not a separate beat: the panel and the shot appear on the
            // same frame, so the player never reads the room's usual distance and then the close-up.
            // A failure to frame leaves the wide shot, which is the old behaviour rather than a bug.
            //
            // The portrait frames whoever the active scene is about: Q for the prologue, B for the
            // imagining (she is on stage the moment BeginDialogue showed her), N for her first class.
            // Framing Q during the imagination was the "B's shot shows no B" defect — the shot is
            // defined by the head it looks at, so the scene has to name the right head.
            if (_shotCamera != null)
            {
                _shotCamera.Begin(SpeakerForScene(_activeScene),
                    _protagonist != null ? _protagonist.Root : null,
                    _layout != null ? _layout.dialogueShot : null);
            }
        }

        /// <summary>The figure the dialogue portrait looks at for one scene. Null: no portrait, wide shot.</summary>
        private SkinnedFigure SpeakerForScene(QuizScene scene)
        {
            switch (scene)
            {
                case QuizScene.ImaginedBiologyTeacher:
                    return _imaginedTeacherB;
                case QuizScene.TeacherFirstClass:
                    return _teacherFigure;
                case QuizScene.ClassroomOpening:
                    return _qFigure;
                default:
                    return null;
            }
        }

        private void ResumeWorldAfterDialogue()
        {
            RestoreWorldState();
            if (_buildComplete)
            {
                if (_playerMovement != null)
                {
                    _playerMovement.enabled = true;
                    _playerMovement.InputEnabled = true;
                }

                if (_playerInteractor != null) _playerInteractor.enabled = true;
                if (_playerCharacterController != null) _playerCharacterController.enabled = true;
            }
            else if (_characterSheet != null)
            {
                // Character build is still unfinished, so the paper sheet comes back with the world.
                _characterSheet.SetVisible(true);
            }
        }

        private void RestoreWorldState()
        {
            if (!_worldPaused) return;
            _worldPaused = false;
            GamePauseController.Release(GamePauseController.DialogueReason);

            // Every un-pause path goes through here, which is the only reason the shot is guaranteed to
            // be handed back; End() is idempotent, so the curtain scene can call it too without harm.
            if (_shotCamera != null) _shotCamera.End();

            // After the portrait has put the lens back -- or the room never had one -- the shots may take
            // the camera again, but only once the player is the thing walking around in the room.
            if (_fixedShots != null) _fixedShots.AllowCuts = _buildComplete;
            ApplyGamePreferences();
        }

        /// <summary>The printed scene note in the lower-left corner, or null before the canvas exists.</summary>
        private Image _promptPlate;

        private void CreateInteractionPrompt(Transform canvas)
        {
            // A pasted note, not a debug box: shaded paper, one oxblood column edge, a printed
            // overline, ink type. It stays clear of the status rail on the right and hides itself
            // whenever there is no line to read.
            _promptPlate = SheetWidgets.CreateOverlay(canvas, "Interaction Prompt Background",
                VisualIdentity.WithAlpha(VisualIdentity.PaperShade, 0.93f),
                SheetWidgets.Area(0.018f, 0.030f, 0.400f, 0.170f));
            DesignWidgets.AddPixelFrame(_promptPlate.transform,
                VisualIdentity.WithAlpha(VisualIdentity.Rule, 0.85f), 2f);
            SheetWidgets.CreateOverlay(_promptPlate.transform, "Prompt Edge",
                VisualIdentity.WithAlpha(VisualIdentity.Oxblood, 0.9f),
                SheetWidgets.Area(0f, 0f, 0.016f, 1f));
            SheetWidgets.CreateLabel(_promptPlate.transform, "Prompt Overline",
                SheetWidgets.Area(0.045f, 0.775f, 0.96f, 0.955f), "现场提示", 12,
                VisualIdentity.WithAlpha(VisualIdentity.Ochre, 0.92f));
            _interactionPrompt = SheetWidgets.CreateText(_promptPlate.transform, "Interaction Prompt",
                SheetWidgets.Area(0.045f, 0.140f, 0.96f, 0.740f), "先完成五项属性的点数分配。",
                20, VisualIdentity.Ink, TextAnchor.MiddleLeft);
        }

        /// <summary>Writes the prompt and shows or hides its printed plate with it.</summary>
        private void SetPrompt(string message)
        {
            if (_interactionPrompt == null) return;
            _interactionPrompt.text = message ?? string.Empty;
            SyncPromptPlate();
        }

        private void SyncPromptPlate()
        {
            if (_promptPlate == null || _interactionPrompt == null) return;
            bool show = !string.IsNullOrEmpty(_interactionPrompt.text);
            if (_promptPlate.gameObject.activeSelf != show) _promptPlate.gameObject.SetActive(show);
        }

        private void AddNameMarker(Transform parent, string marker)
        {
            GameObject markerObject = new GameObject("Temporary Name Marker", typeof(TextMesh));
            markerObject.transform.SetParent(parent, false);
            markerObject.transform.localPosition = new Vector3(0f, 1.9f, 0f);
            TextMesh text = markerObject.GetComponent<TextMesh>();
            text.font = UiTypeface.Sans;
            text.text = marker;
            text.fontSize = 48;
            text.characterSize = 0.08f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = VisualIdentity.Backdrop;
        }
    }
}
