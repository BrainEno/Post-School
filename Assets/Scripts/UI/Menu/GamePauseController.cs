using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PostSchool.Ui.Menu
{
    /// <summary>
    /// One owner for <see cref="Time.timeScale"/>. The dialogue, the pause menu and a scene transition
    /// used to be able to pause and resume over the top of one another: the dialogue saved whatever
    /// scale it found, so a menu opened during a conversation could leave the room permanently frozen.
    /// A named reason is held until its owner releases it; the world runs only when nobody holds one.
    /// </summary>
    public static class GamePauseController
    {
        public const string DialogueReason = "dialogue";
        public const string MenuReason = "menu";
        public const string LoadingReason = "loading";

        private static readonly HashSet<string> Reasons = new HashSet<string>(System.StringComparer.Ordinal);

        public static bool IsPaused => Reasons.Count > 0;

        public static bool HasReason(string reason)
        {
            return !string.IsNullOrEmpty(reason) && Reasons.Contains(reason);
        }

        public static int ReasonCount => Reasons.Count;

        public static void Hold(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return;
            bool wasEmpty = Reasons.Count == 0;
            Reasons.Add(reason);
            if (wasEmpty) Time.timeScale = 0f;
        }

        public static void Release(string reason)
        {
            if (string.IsNullOrEmpty(reason) || !Reasons.Remove(reason)) return;
            if (Reasons.Count == 0) Time.timeScale = 1f;
        }

        public static void ReleaseAllExcept(string reason)
        {
            if (Reasons.Count == 0) return;
            if (string.IsNullOrEmpty(reason))
            {
                Reset();
                return;
            }

            Reasons.Clear();
            Reasons.Add(reason);
            Time.timeScale = 0f;
        }

        public static void Reset()
        {
            Reasons.Clear();
            Time.timeScale = 1f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlaySessionStart()
        {
            Reset();
            SceneManager.sceneLoaded -= ReleaseStaleReasonsOnSceneLoad;
            SceneManager.sceneLoaded += ReleaseStaleReasonsOnSceneLoad;
        }

        private static void ReleaseStaleReasonsOnSceneLoad(Scene scene, LoadSceneMode mode)
        {
            // A freshly loaded scene has no dialogue panel and no menu yet. Any reason surviving a
            // scene load belongs to an object Unity already destroyed; keeping it would freeze the
            // new scene before its first frame. A loading transition must re-hold its reason after
            // the load if it still needs the pause.
            Reset();
        }
    }
}
