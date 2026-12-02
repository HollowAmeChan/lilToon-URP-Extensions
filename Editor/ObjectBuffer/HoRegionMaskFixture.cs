using System;
using System.Linq;
using lilToon.URP.Extensions.CharacterSpecialization;
using UnityEngine;
using Object = UnityEngine.Object;

namespace lilToon.URP.Extensions.ObjectBuffer
{
    [Flags]
    public enum RegionFixtureRole { Subject = 1, Face = 2, FrontHair = 4, Eye = 8 }

    public sealed class RegionFixture
    {
        public string name;
        public RegionFixtureRole roles;
        public Object[] renderers;
        public bool includeChildren = true;
        public Color displayColor = new(.75f, .75f, .75f, 1f);

        public static void Add(HoObjectBufferGroup mask, RegionFixture entry)
        {
            if (entry.renderers != null)
            {
                mask.useExplicitSurfaceScope = true;
                mask.includeSurfaceChildren = entry.includeChildren;
                mask.surfaceScope = (mask.surfaceScope ?? Array.Empty<Object>()).Concat(entry.renderers).Distinct().ToArray();
            }
            mask.surfaceDebugColor = entry.displayColor;
            mask.selections.Add(new HoObjectBufferSelectionEntry { name = entry.name, localId = entry.name,
                includeChildren = entry.includeChildren, renderers = entry.renderers, displayColor = entry.displayColor });
            if (entry.roles == 0) return;

            var binding = mask.GetComponent<HoCharacterSpecializationRegions>();
            if (binding == null) binding = mask.gameObject.AddComponent<HoCharacterSpecializationRegions>();
            binding.objectGroup = mask;
            if ((entry.roles & RegionFixtureRole.Subject) != 0) binding.subjectOutline = AddRole(mask, "subject", entry);
            if ((entry.roles & RegionFixtureRole.Face) != 0) binding.face = AddRole(mask, "face", entry);
            if ((entry.roles & RegionFixtureRole.FrontHair) != 0) binding.frontHair = AddRole(mask, "frontHair", entry);
            if ((entry.roles & RegionFixtureRole.Eye) != 0) binding.eyes = AddRole(mask, "eyes", entry);
        }

        private static string AddRole(HoObjectBufferGroup mask, string role, RegionFixture input)
        {
            string id = "$fixture/" + role;
            var entry = mask.selections.Find(selection => selection.localId == id);
            if (entry == null)
            {
                entry = new HoObjectBufferSelectionEntry { name = role, localId = id, includeChildren = input.includeChildren };
                mask.selections.Add(entry);
            }
            entry.renderers = (entry.renderers ?? Array.Empty<Object>()).Concat(input.renderers ?? Array.Empty<Object>()).Distinct().ToArray();
            return id;
        }
    }
}
