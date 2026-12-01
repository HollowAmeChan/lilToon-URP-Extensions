using System.Collections.Generic;
using UnityEngine;

namespace lilToon.URP.Extensions.ReferenceFrame
{
    /// <summary>Renderer-scoped frame producers. No identity, OB group, part names or camera state.</summary>
    public static class HoReferenceFrameRegistry
    {
        private static readonly List<HoReferenceFrame> Sources = new List<HoReferenceFrame>();
        internal static void Register(HoReferenceFrame source) { if (!Sources.Contains(source)) Sources.Add(source); }
        internal static void Unregister(HoReferenceFrame source) => Sources.Remove(source);
        public static IReadOnlyList<HoReferenceFrame> GetActiveSources() => Sources;
        public static bool TryGetFrame(Renderer renderer, out HoReferenceFrameData data)
        {
            data = default;
            if (renderer == null) return false;
            HoReferenceFrame found = null;
            foreach (var source in Sources)
            {
                if (source == null || !source.TryGetFrame(out var sample)) continue;
                foreach (var target in source.GetTargetRenderers())
                {
                    if (target != renderer) continue;
                    if (found != null && found != source)
                    {
                        data = default;
                        return false; // Ambiguous producer, no overwrite priority.
                    }
                    found = source;
                    data = sample;
                    break;
                }
            }
            return found != null;
        }
    }
}
