using UnityEngine.Rendering;

namespace lilToon.URP.Extensions
{
    internal static class HoVolumeActivation
    {
        // The resolved stack keeps default-profile values but clears their override flags.
        internal static bool IsEnabled(VolumeComponent component, BoolParameter parameter) =>
            component != null && component.active && parameter != null && parameter.value;
    }
}
