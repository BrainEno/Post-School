using System;
using System.Collections;
using PostSchool.Prototype;
using PostSchool.Ui;
using PostSchool.Ui.Design;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace PostSchool.Ui.Menu
{
    /// <summary>
    /// Persistent front-end owner. It starts in <c>PostSchool_Boot</c>, shows a real loading page while
    /// preloading the painted title ground, opens the three-item main menu, and stays alive into the
    /// classroom so Esc can open the pause/save/load/settings page. Every entry into the game now
    /// goes through this menu: <see cref="PrototypeSceneBootstrap"/> redirects a direct Prototype-scene
    /// Play to the Boot scene unless a real start/load request is pending.
    /// </summary>
    public sealed class FrontEndShell : MonoBehaviour
    {
        public const string BootSceneName = "PostSchool_Boot";
        public const string GameSceneName = "PostSchool_Prototype";
        public const string BackdropResource = "Art/main_menu_backdrop";

        private static FrontEndShell _instance;

        private Canvas _canvas;
        private GameObject _cameraObject;
        private Texture2D _backdrop;
        private LoadingScreenView _loading;
        private MainMenuView _menu;
        private PauseMenuView _pause;
        private SaveSlotView _slots;
        private SettingsView _settings;
        private bool _bootComplete;
        private bool _transitioning;
        private bool _inGame;
        private bool _duplicate;
        private float _minimumBootEnd;
        private string _migrationNotice = "记录保存在本机；不上传，也不改动作者原文。";

        public static FrontEndShell Instance => _instance;

        public bool IsBootComplete => _bootComplete;

        public bool IsTransitioning => _transitioning;

        public bool IsInGame => _inGame;

        public bool IsLoadingVisible => _loading != null && _loading.IsVisible;

        public bool IsMainMenuVisible => _menu != null && _menu.IsVisible;

        public bool IsPauseMenuVisible => _pause != null && _pause.IsVisible;

        public bool IsSettingsVisible => _settings != null && _settings.IsVisible;

        public bool IsSlotViewVisible => _slots != null && _slots.IsVisible;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                _duplicate = true;
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
            GamePauseController.Reset();
            GamePreferences.Load();
            GamePreferences.Apply();
            if (!GameSaveCatalog.TryMigrateLegacySave(out string migrationError))
            {
                _migrationNotice = "旧存档未能迁移：" + migrationError;
                Debug.LogWarning(_migrationNotice);
            }

            SceneManager.sceneLoaded += OnSceneLoaded;
            EnsureFrontEndCamera();
            BuildUi();
        }

        private void Start()
        {
            if (_duplicate || _instance != this) return;
            _minimumBootEnd = Time.unscaledTime + 1.35f;
            _menu.Show(false);
            _pause.Show(false);
            _slots.Hide();
            _settings.Show(false);
            _loading.Show("正在铺开课室登记簿……", 4);
            StartCoroutine(BootSequence());
        }

        private void Update()
        {
            if (_duplicate || _instance != this || _transitioning || !_bootComplete) return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.escapeKey.wasPressedThisFrame) return;

            if (_settings.IsVisible)
            {
                _settings.Close();
                return;
            }

            if (_slots.IsVisible)
            {
                _slots.Close();
                return;
            }

            if (!_inGame) return;
            if (_pause.IsVisible) ResumeGame();
            else OpenPauseMenu();
        }

        private void OnDestroy()
        {
            if (_instance != this) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_settings != null) _settings.Dispose();
            GameLaunchRequest.Reset();
            GamePauseController.Reset();
            _instance = null;
        }

        private void BuildUi()
        {
            _canvas = MenuWidgets.CreateCanvas(transform, "Front End UI", 100);
            Transform canvas = _canvas.transform;
            _menu = new MainMenuView(canvas, null,
                () => OpenSlots(SaveSlotAction.NewGame),
                ContinueMostRecent,
                () => OpenSlots(SaveSlotAction.LoadGame),
                () => _settings.Show(true),
                QuitGame);
            _pause = new PauseMenuView(canvas,
                ResumeGame,
                () => OpenSlots(SaveSlotAction.SaveGame),
                () => OpenSlots(SaveSlotAction.LoadGame),
                () => _settings.Show(true),
                ReturnToMainMenu);
            _slots = new SaveSlotView(canvas);
            _settings = new SettingsView(canvas, null);
            _loading = new LoadingScreenView(canvas, null);

            _slots.Confirmed += OnSlotConfirmed;
            _slots.Cancelled += OnSlotCancelled;
            _menu.Refresh(GameSaveCatalog.DescribeAll(), GameLaunchRequest.ActiveSlotIndex);

            // All five pages now live inside one 16:9 safe stage. Without it a wide or tall Game view
            // stretches their normalised anchors, which is what pushed the right-hand card and the
            // sheet's reading column outside the visible frame.
            UiSafeStage.Install(_canvas, MenuPalette.Backdrop);
        }

        private void EnsureFrontEndCamera()
        {
            _cameraObject = new GameObject("Front End Camera", typeof(Camera), typeof(AudioListener));
            _cameraObject.transform.SetParent(transform, false);
            _cameraObject.tag = "MainCamera";
            Camera camera = _cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = MenuPalette.Backdrop;
            camera.cullingMask = 0;
            camera.depth = -100f;
            camera.orthographic = true;
        }

        private IEnumerator BootSequence()
        {
            yield return null;
            _loading.SetHintsVisible(GamePreferences.Current.showLoadingHints);

            ResourceRequest backdropRequest = Resources.LoadAsync<Texture2D>(BackdropResource);
            while (!backdropRequest.isDone)
            {
                _loading.SetProgress(backdropRequest.progress * 0.22f);
                yield return null;
            }

            _backdrop = backdropRequest.asset as Texture2D;
            _loading.SetBackdrop(_backdrop);
            _menu.SetBackdrop(_backdrop);
            if (_backdrop == null) Debug.LogWarning("Main-menu backdrop is missing at Resources/" + BackdropResource + ".");
            _loading.NextStage("正在核对角色与字体……");

            ResourceRequest fontRequest = Resources.LoadAsync<Font>(UiTypeface.ShippedFontResource);
            while (!fontRequest.isDone) yield return null;
            _loading.NextStage("正在翻看本机记录……");

            _menu.Refresh(GameSaveCatalog.DescribeAll(), GameLaunchRequest.ActiveSlotIndex);
            _menu.SetNotice(_migrationNotice);
            _loading.NextStage("正在擦净黑板……");

            float start = Time.unscaledTime;
            while (Time.unscaledTime < _minimumBootEnd)
            {
                float elapsed = Mathf.Clamp01((Time.unscaledTime - start) / Mathf.Max(0.01f, _minimumBootEnd - start));
                _loading.SetProgress(0.75f + elapsed * 0.2f);
                yield return null;
            }

            _loading.NextStage("可以开始了。");
            _loading.SetProgress(1f);
            yield return new WaitForSecondsRealtime(0.18f);
            _bootComplete = true;
            ShowMainMenu();
        }

        private void ShowMainMenu()
        {
            _inGame = false;
            _transitioning = false;
            GamePauseController.Reset();
            _cameraObject.SetActive(true);
            _loading.Hide();
            _pause.Show(false);
            _slots.Hide();
            _settings.Show(false);
            _menu.Show(true);
            _menu.SetBackdrop(_backdrop);
            _menu.Refresh(GameSaveCatalog.DescribeAll(), GameLaunchRequest.ActiveSlotIndex);
            _menu.SetNotice(_migrationNotice);
        }

        private void OpenSlots(SaveSlotAction action)
        {
            if (_transitioning) return;
            _slots.Open(action, GameSaveCatalog.DescribeAll());
        }

        private void ContinueMostRecent()
        {
            GameSaveSummary[] summaries = GameSaveCatalog.DescribeAll();
            GameSaveSummary newest = null;
            for (int i = 0; i < summaries.Length; i++)
            {
                if (summaries[i].Exists && summaries[i].Readable
                    && (newest == null || summaries[i].LastWriteUtc > newest.LastWriteUtc))
                {
                    newest = summaries[i];
                }
            }

            if (newest == null)
            {
                _menu.SetNotice("没有可继续的记录；请先开始新游戏。");
                return;
            }

            BeginGameLoad(newest.SlotIndex);
        }

        private void BeginGameLoad(int slot)
        {
            GameLaunchRequest.BeginLoad(slot);
            BeginTransition(GameSceneName, "正在翻开记录 " + slot.ToString("00") + "……");
        }

        private void BeginTransition(string sceneName, string stage)
        {
            if (_transitioning) return;
            _transitioning = true;
            GamePauseController.Release(GamePauseController.MenuReason);
            // Switch the front-end camera before the new scene starts. PrototypeSceneBootstrap calls
            // Camera.main in Start; an active shell camera tagged MainCamera could win that lookup
            // even though it renders nothing, and then be disabled under the classroom's own rig.
            _cameraObject.SetActive(sceneName != GameSceneName);
            _menu.Show(false);
            _pause.Show(false);
            _slots.Hide();
            _settings.Show(false);
            _loading.Show(stage, 3);
            _loading.SetHintsVisible(GamePreferences.Current.showLoadingHints);
            StartCoroutine(LoadSceneRoutine(sceneName));
        }

        private IEnumerator LoadSceneRoutine(string sceneName)
        {
            yield return null;
            AsyncOperation operation = null;
            try
            {
                operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            }
            catch (Exception exception)
            {
                Debug.LogError("Could not load scene '" + sceneName + "': " + exception.Message);
                _transitioning = false;
                if (_inGame) ResumeGame();
                else ShowMainMenu();
                yield break;
            }

            if (operation == null)
            {
                _transitioning = false;
                ShowMainMenu();
                yield break;
            }

            operation.allowSceneActivation = false;
            while (operation.progress < 0.9f)
            {
                _loading.SetProgress(Mathf.Clamp01(operation.progress / 0.9f));
                yield return null;
            }

            _loading.NextStage("正在打开门……");
            yield return new WaitForSecondsRealtime(0.16f);
            _loading.SetProgress(1f);
            operation.allowSceneActivation = true;
            while (!operation.isDone) yield return null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (_instance != this || _duplicate) return;
            _transitioning = false;
            GamePauseController.Release(GamePauseController.MenuReason);

            if (scene.name == BootSceneName)
            {
                if (_bootComplete) ShowMainMenu();
                return;
            }

            if (scene.name == GameSceneName)
            {
                _inGame = true;
                _cameraObject.SetActive(false);
                _loading.Hide();
                _menu.Show(false);
                _pause.Show(false);
                _slots.Hide();
                _settings.Show(false);
                GamePreferences.Apply();
                return;
            }

            _loading.Hide();
        }

        private void OpenPauseMenu()
        {
            if (!_inGame || _transitioning) return;
            PrototypeSceneBootstrap bootstrap = FindObjectOfType<PrototypeSceneBootstrap>();
            if (bootstrap != null && bootstrap.IsFrontEndBlocked) return;
            GamePauseController.Hold(GamePauseController.MenuReason);
            _pause.Show(true);
            _pause.SetStatus("当前记录位 " + GameLaunchRequest.ActiveSlotIndex.ToString("00")
                + " · Esc 返回教室 · 未保存的进度不会自动写入");
        }

        private void ResumeGame()
        {
            _pause.Show(false);
            _slots.Hide();
            _settings.Show(false);
            GamePauseController.Release(GamePauseController.MenuReason);
        }

        private void ReturnToMainMenu()
        {
            GameLaunchRequest.Reset();
            BeginTransition(BootSceneName, "正在合上课室登记簿……");
        }

        private void QuitGame()
        {
#if UNITY_EDITOR
            Debug.Log("Front-end quit requested. In the Editor, stop Play Mode from the toolbar.");
#else
            Application.Quit();
#endif
        }

        private void OnSlotConfirmed(int slot, SaveSlotAction action)
        {
            if (action == SaveSlotAction.SaveGame)
            {
                SaveCurrentGame(slot);
                return;
            }

            if (action == SaveSlotAction.NewGame) GameLaunchRequest.BeginNewGame(slot);
            else GameLaunchRequest.BeginLoad(slot);
            BeginTransition(GameSceneName,
                action == SaveSlotAction.NewGame ? "正在写下第一页……" : "正在翻开记录 " + slot.ToString("00") + "……");
        }

        private void SaveCurrentGame(int slot)
        {
            PrototypeSceneBootstrap bootstrap = FindObjectOfType<PrototypeSceneBootstrap>();
            string message;
            if (bootstrap == null)
            {
                message = "保存失败：当前不在教室场景中。";
            }
            else
            {
                bool saved = bootstrap.SaveGame(slot, out string error);
                message = saved ? "记录 " + slot.ToString("00") + " 已保存。" : "保存失败：" + error;
            }

            _slots.Hide();
            _pause.Show(true);
            _pause.SetStatus(message);
            _menu.Refresh(GameSaveCatalog.DescribeAll(), GameLaunchRequest.ActiveSlotIndex);
        }

        private void OnSlotCancelled()
        {
            if (_inGame) _pause.Show(true);
            else _menu.Show(true);
        }
    }
}
