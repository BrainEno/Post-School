using UnityEngine;

namespace PostSchool.Ui.Menu
{
    public enum GameLaunchMode
    {
        None,
        NewGame,
        LoadGame,
    }

    /// <summary>
    /// The one message the front end leaves for the classroom bootstrap. A scene load destroys the
    /// caller's UI, so the request lives in a tiny static mailbox rather than in a DontDestroyOnLoad
    /// reference to a scene object. The bootstrap consumes it once.
    ///
    /// The mailbox is also the entry gate: the classroom must never be the first screen. A direct
    /// Prototype-scene Play (or a Player build that somehow starts there) has no pending request, so
    /// <c>PrototypeSceneBootstrap</c> redirects to <c>PostSchool_Boot</c> and the three-item
    /// main menu. PlayMode tests that load the classroom directly arm a real new-game request first.
    /// </summary>
    public static class GameLaunchRequest
    {
        private const int DefaultSlot = 1;

        public static GameLaunchMode Mode { get; private set; } = GameLaunchMode.None;

        /// <summary>True when the player really chose 开始游戏 / 加载游戏. Used by the entry guard.</summary>
        public static bool HasPendingRequest => Mode != GameLaunchMode.None;

        public static int ActiveSlotIndex { get; private set; } = DefaultSlot;

        public static void BeginNewGame(int slot)
        {
            ActiveSlotIndex = GameSaveCatalog.ClampSlot(slot);
            Mode = GameLaunchMode.NewGame;
        }

        public static void BeginLoad(int slot)
        {
            ActiveSlotIndex = GameSaveCatalog.ClampSlot(slot);
            Mode = GameLaunchMode.LoadGame;
        }

        public static void SetActiveSlot(int slot)
        {
            ActiveSlotIndex = GameSaveCatalog.ClampSlot(slot);
        }

        public static bool TryConsume(out GameLaunchMode mode, out int slot)
        {
            mode = Mode;
            slot = ActiveSlotIndex;
            bool hasRequest = Mode != GameLaunchMode.None;
            Mode = GameLaunchMode.None;
            return hasRequest;
        }

        public static void Reset()
        {
            Mode = GameLaunchMode.None;
            ActiveSlotIndex = DefaultSlot;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlaySessionStart()
        {
            Reset();
        }
    }
}
