using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace WholeRoomBoundingBoxEnlarger
{
    [BepInPlugin("kasa.gogh.wholeroomboundingboxenlarger", "WholeRoomBoundingBoxEnlarger", "1.1.0")]
    public class Core : BasePlugin
    {
        internal static Core Instance;
        internal PluginDriver Driver;
        internal const string MenuPath = "CommonCanvas/UIPartsGroup/Header/P_RoomTopRightMenuObject/Adjust/EnvrionmentGroup";
        private readonly Dictionary<int, BoundsState> bounds = new();
        private readonly Dictionary<int, RoomToggle> toggles = new();
        private readonly Dictionary<int, RoomSceneState> roomScenes = new();
        private readonly Dictionary<int, int> watcherScenes = new();
        private readonly List<int> staleBounds = new();
        private readonly List<int> staleToggles = new();
        private readonly List<int> staleScenes = new();
        private readonly Stack<Transform> pendingTransforms = new();
        private ConfigEntry<bool> enabled;
        private float nextReferenceCheck;
        private bool initializationRunning;
        private bool shuttingDown;

        public override void Load()
        {
            Instance = this;
            try { ClassInjector.RegisterTypeInIl2Cpp<RoomHierarchyWatcher>(); }
            catch { }
            try { ClassInjector.RegisterTypeInIl2Cpp<PluginDriver>(); }
            catch { }
            RoomHierarchyWatcher.Changed = OnWatcherChanged;
            enabled = Config.Bind("General", "Enabled", true, "Enlarge room bounds");

            var host = new GameObject("WholeRoomBoundingBoxEnlarger");
            UnityEngine.Object.DontDestroyOnLoad(host);
            Driver = host.AddComponent<PluginDriver>();

            SceneManager.add_sceneLoaded(DelegateSupport.ConvertDelegate<UnityAction<Scene, LoadSceneMode>>((Action<Scene, LoadSceneMode>)OnSceneLoaded));
            SceneManager.add_sceneUnloaded(DelegateSupport.ConvertDelegate<UnityAction<Scene>>((Action<Scene>)OnSceneUnloaded));
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (IsRoomScene(scene.name)) RequestInitialization();
        }

        private void OnSceneUnloaded(Scene scene)
        {
            if (IsRoomScene(scene.name)) CleanupDeadObjects();
        }

        internal void Tick()
        {
            float now = Time.realtimeSinceStartup;
            float deltaTime = Time.unscaledDeltaTime;
            bool lostToggle = false;

            staleToggles.Clear();
            foreach (var pair in toggles)
            {
                if (pair.Value.IsAlive)
                    pair.Value.UpdateHover(now, deltaTime);
                else
                    staleToggles.Add(pair.Key);
            }
            foreach (int id in staleToggles)
            {
                toggles[id].Destroy();
                toggles.Remove(id);
                lostToggle = true;
            }
            if (lostToggle) RequestInitialization();

            // A 1 Hz null-reference check catches reconstruction below a watched
            // direct child. It performs no language read or hierarchy traversal.
            if (now >= nextReferenceCheck)
            {
                nextReferenceCheck = now + 1f;
                bool lostBounds = CleanupDeadBounds();
                if (lostBounds) RequestInitialization();
            }
        }

        private static bool IsRoomScene(string sceneName)
            => sceneName == "S_RoomScene" || sceneName == "S_RoomMultiScene";

        private void RequestInitialization()
        {
            if (shuttingDown || initializationRunning) return;
            initializationRunning = true;
            Driver.StartCoroutine(InitializeRoomScenes().WrapToIl2Cpp());
        }

        private IEnumerator InitializeRoomScenes()
        {
            // Scene initialization and room prefab construction are asynchronous.
            // Retry only during this transition, then stop completely.
            for (int attempt = 0; attempt < 40 && !shuttingDown; attempt++)
            {
                bool ready = false;
                try
                {
                    CleanupDeadObjects();
                    ready = SetupLoadedRoomScenes();
                }
                catch { }

                if (ready)
                {
                    initializationRunning = false;
                    yield break;
                }
                yield return new WaitForSecondsRealtime(0.25f);
            }
            initializationRunning = false;
        }

        private bool SetupLoadedRoomScenes()
        {
            bool ready = true;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded || !IsRoomScene(scene.name)) continue;

                if (!roomScenes.TryGetValue(scene.handle, out RoomSceneState state))
                {
                    state = new RoomSceneState(scene);
                    roomScenes.Add(scene.handle, state);
                }
                if (!EnsureSceneReady(state)) ready = false;
            }
            return ready;
        }

        private bool EnsureSceneReady(RoomSceneState state)
        {
            if (state.Context == null)
            {
                foreach (GameObject root in state.Scene.GetRootGameObjects())
                {
                    if (root.name != "SceneContext") continue;
                    state.Context = root.transform;
                    state.ContextWatcher = AttachWatcher(state.Context, state.Scene.handle);
                    break;
                }
            }
            if (state.Context == null) return false;

            if (state.RoomParent == null)
            {
                state.RoomParent = state.Context.Find("RoomObjectParent");
                if (state.RoomParent != null)
                    state.RoomWatcher = AttachWatcher(state.RoomParent, state.Scene.handle);
            }
            bool boundsReady = state.RoomParent != null && FindBounds(state.RoomParent);

            if (state.Menu == null) state.Menu = state.Context.Find(MenuPath);
            bool toggleReady = false;
            if (state.Menu != null)
            {
                int id = state.Menu.GetInstanceID();
                if (!toggles.TryGetValue(id, out RoomToggle toggle) || !toggle.IsAlive)
                {
                    toggle = RoomToggle.Create(state.Menu, ToggleEnabled);
                    if (toggle != null) toggles[id] = toggle;
                }
                toggleReady = toggle != null && toggle.IsAlive;
                if (state.MenuWatcher == null)
                    state.MenuWatcher = AttachWatcher(state.Menu, state.Scene.handle);
            }

            if (toggleReady) toggles[state.Menu.GetInstanceID()].Refresh(enabled.Value);
            return boundsReady && toggleReady;
        }

        private RoomHierarchyWatcher AttachWatcher(Transform target, int sceneHandle)
        {
            var watcher = target.gameObject.AddComponent<RoomHierarchyWatcher>();
            watcherScenes[watcher.GetInstanceID()] = sceneHandle;
            return watcher;
        }

        private void OnWatcherChanged(int watcherId, bool destroyed)
        {
            if (!watcherScenes.TryGetValue(watcherId, out int sceneHandle)) return;
            if (destroyed) watcherScenes.Remove(watcherId);
            if (shuttingDown) return;
            if (roomScenes.TryGetValue(sceneHandle, out RoomSceneState state))
            {
                if (state.RoomParent == null) state.RoomWatcher = null;
                if (state.Menu == null) state.MenuWatcher = null;
            }
            RequestInitialization();
        }

        private bool FindBounds(Transform root)
        {
            bool found = false;
            pendingTransforms.Clear();
            pendingTransforms.Push(root);
            while (pendingTransforms.Count > 0)
            {
                Transform node = pendingTransforms.Pop();
                if (node.name.Contains("P_RoomBase"))
                {
                    Transform target = node.Find("RoomParameters/BoundingBoxes/WholeRoomBoundingBox");
                    if (target != null)
                    {
                        found = true;
                        int id = target.GetInstanceID();
                        if (!bounds.ContainsKey(id))
                        {
                            var state = new BoundsState(target);
                            bounds.Add(id, state);
                            state.Apply(enabled.Value);
                        }
                    }
                    continue;
                }
                for (int i = 0; i < node.childCount; i++)
                    pendingTransforms.Push(node.GetChild(i));
            }
            pendingTransforms.Clear();
            return found;
        }

        private bool CleanupDeadBounds()
        {
            staleBounds.Clear();
            foreach (var pair in bounds)
                if (pair.Value.Target == null) staleBounds.Add(pair.Key);
            foreach (int id in staleBounds) bounds.Remove(id);
            return staleBounds.Count > 0;
        }

        private void CleanupDeadObjects()
        {
            CleanupDeadBounds();

            staleToggles.Clear();
            foreach (var pair in toggles)
                if (!pair.Value.IsAlive) staleToggles.Add(pair.Key);
            foreach (int id in staleToggles)
            {
                toggles[id].Destroy();
                toggles.Remove(id);
            }

            staleScenes.Clear();
            foreach (var pair in roomScenes)
                if (!pair.Value.Scene.IsValid() || !pair.Value.Scene.isLoaded)
                    staleScenes.Add(pair.Key);
            foreach (int id in staleScenes)
            {
                roomScenes[id].DetachWatchers(false);
                roomScenes.Remove(id);
            }
        }

        private void ToggleEnabled()
        {
            try
            {
                enabled.Value = !enabled.Value;
                Refresh();
                Config.Save();
            }
            catch { }
        }

        private void Refresh()
        {
            foreach (var state in bounds.Values) state.Apply(enabled.Value);
            foreach (var toggle in toggles.Values) toggle.Refresh(enabled.Value);
        }

        internal void Shutdown()
        {
            shuttingDown = true;
            foreach (var state in bounds.Values) state.Apply(false);
            foreach (var scene in roomScenes.Values) scene.DetachWatchers(true);
            foreach (var toggle in toggles.Values) toggle.Destroy();
            RoomHierarchyWatcher.Changed = null;
            bounds.Clear();
            toggles.Clear();
            roomScenes.Clear();
            watcherScenes.Clear();
            staleBounds.Clear();
            staleToggles.Clear();
            staleScenes.Clear();
            pendingTransforms.Clear();
        }

        private sealed class RoomSceneState
        {
            public readonly Scene Scene;
            public Transform Context;
            public Transform RoomParent;
            public Transform Menu;
            public RoomHierarchyWatcher ContextWatcher;
            public RoomHierarchyWatcher RoomWatcher;
            public RoomHierarchyWatcher MenuWatcher;

            public RoomSceneState(Scene scene) { Scene = scene; }

            public void DetachWatchers(bool destroy)
            {
                Detach(ContextWatcher, destroy);
                Detach(RoomWatcher, destroy);
                Detach(MenuWatcher, destroy);
                ContextWatcher = RoomWatcher = MenuWatcher = null;
            }

            private static void Detach(RoomHierarchyWatcher watcher, bool destroy)
            {
                if (watcher == null) return;
                if (destroy) UnityEngine.Object.Destroy(watcher);
            }
        }

        private sealed class BoundsState
        {
            public readonly Transform Target;
            private readonly Vector3 originalScale;
            private readonly Vector3 originalPosition;
            private bool applied;

            public BoundsState(Transform target)
            {
                Target = target;
                originalScale = target.localScale;
                originalPosition = target.localPosition;
            }

            public void Apply(bool value)
            {
                if (Target == null || applied == value) return;
                Target.localScale = value ? new Vector3(10f, 10f, 10f) : originalScale;
                Target.localPosition = value ? new Vector3(0f, -3f, 0f) : originalPosition;
                applied = value;
            }
        }
    }

    public sealed class PluginDriver : MonoBehaviour
    {
        public PluginDriver(IntPtr pointer) : base(pointer) { }

        private void Update()
        {
            Core.Instance?.Tick();
        }

        private void OnApplicationQuit()
        {
            Core.Instance?.Shutdown();
        }
    }
}
