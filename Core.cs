using System;
using System.Collections;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(WholeRoomBoundingBoxEnlarger.Core), "WholeRoomBoundingBoxEnlarger", "1.0.9", "kasa", null)]
[assembly: MelonGame("gogh Japan", "gogh")]
[assembly: MelonPriority(100)]

namespace WholeRoomBoundingBoxEnlarger
{
    public class Core : MelonMod
    {
        private const string ROOT_PATH = "SceneContext/RoomObjectParent";
        private const string SEARCH_KEYWORD = "P_RoomBase";
        private static readonly string[] SUB_PATH_PARTS = { "RoomParameters", "BoundingBoxes", "WholeRoomBoundingBox" };
        private static readonly Vector3 NEW_SCALE = new Vector3(10f, 10f, 10f);
        private static readonly Vector3 NEW_LOCAL_POS = new Vector3(0f, -3f, 0f);

        public override void OnSceneWasInitialized(int buildIndex, string sceneName)
        {
            // 场景过滤：只处理指定场景
            if (sceneName != "S_RoomScene" && sceneName != "S_RoomMultiScene")
                return;

            MelonCoroutines.Start(DelayedModify());
        }

        private static IEnumerator DelayedModify()
        {
            yield return new WaitForSeconds(2f);

            // 第一次尝试
            bool success = TryModifyWholeRoom();
            if (success)
            {
                MelonLogger.Msg("✅ WholeRoomBoundingBox modified successfully!");
                yield break;
            }

            // 第一次失败，等待后重试
            MelonLogger.Warning("❌ First attempt failed, retrying in 2 seconds...");
            yield return new WaitForSeconds(2f);

            // 第二次尝试
            success = TryModifyWholeRoom();
            if (success)
            {
                MelonLogger.Msg("✅ WholeRoomBoundingBox modified successfully on retry!");
            }
            else
            {
                MelonLogger.Error("❌ WholeRoomBoundingBoxEnlarger failed after retry.");
            }
        }

        private static bool TryModifyWholeRoom()
        {
            try
            {
                ModifyWholeRoom();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void ModifyWholeRoom()
        {
            // Step 1: Find root
            GameObject rootGO = GameObject.Find(ROOT_PATH);
            if (rootGO == null)
                throw new Exception($"Root GameObject '{ROOT_PATH}' not found!");
            Transform root = rootGO.transform;

            // Step 2: DFS to find P_RoomBase
            Stack<Transform> stack = new Stack<Transform>();
            stack.Push(root);
            Transform targetBase = null;

            while (stack.Count > 0)
            {
                Transform t = stack.Pop();
                if (t.name.Contains(SEARCH_KEYWORD))
                {
                    targetBase = t;
                    break;
                }
                for (int i = t.childCount - 1; i >= 0; i--)
                    stack.Push(t.GetChild(i));
            }

            if (targetBase == null)
            {
                string children = "";
                for (int i = 0; i < root.childCount; i++)
                    children += $"'{root.GetChild(i).name}' ";
                throw new Exception($"No object with '{SEARCH_KEYWORD}' in name! Root children: {children}");
            }

            // Step 3: Traverse subpath
            Transform current = targetBase;
            for (int i = 0; i < SUB_PATH_PARTS.Length; i++)
            {
                current = current.Find(SUB_PATH_PARTS[i]);
                if (current == null)
                    throw new Exception($"Missing in path: {SUB_PATH_PARTS[i]}");
            }

            // Step 4: Apply scale & position 
            current.SetLocalPositionAndRotation(NEW_LOCAL_POS, current.localRotation);
            current.localScale = NEW_SCALE;

            // Step 5: Log full path
            string fullPath = current.name;
            Transform p = current.parent;
            while (p != null)
            {
                fullPath = p.name + "/" + fullPath;
                p = p.parent;
            }

            MelonLogger.Msg($"Target: {current.name}");
            MelonLogger.Msg($"Path: {fullPath}");
            MelonLogger.Msg($"Scale: {current.localScale}");
            MelonLogger.Msg($"LocalPos: {current.localPosition}");
        }
    }
}