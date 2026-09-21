using System;
using UnityEngine;

namespace WholeRoomBoundingBoxEnlarger
{
    public sealed class RoomHierarchyWatcher : MonoBehaviour
    {
        public static Action<int, bool> Changed;

        public RoomHierarchyWatcher(IntPtr pointer) : base(pointer) { }

        public void OnTransformChildrenChanged()
        {
            Changed?.Invoke(GetInstanceID(), false);
        }

        public void OnDestroy()
        {
            Changed?.Invoke(GetInstanceID(), true);
        }
    }
}
