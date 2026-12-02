using UnityEngine;

namespace lilToon.URP.Extensions.ObjectBuffer
{
    public readonly struct HoObjectBufferConflict
    {
        public readonly Renderer Renderer;
        public readonly HoObjectBufferGroup WinnerGroup, LoserGroup;

        internal HoObjectBufferConflict(Renderer renderer, HoObjectBufferGroup winner, HoObjectBufferGroup loser)
        {
            Renderer = renderer;
            WinnerGroup = winner;
            LoserGroup = loser;
        }

        public bool Involves(HoObjectBufferGroup group) => WinnerGroup == group || LoserGroup == group;
        public string Describe() => $"{NameOf(Renderer)} 被两个区域遮罩登记，表面归属 {NameOf(WinnerGroup)}，同时也在 {NameOf(LoserGroup)} 的登记范围内。";

        private static string NameOf(Object target) => target != null ? target.name : "已移除";
    }
}
