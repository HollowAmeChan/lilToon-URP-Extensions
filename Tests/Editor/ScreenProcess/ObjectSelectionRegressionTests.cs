using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using lilToon.URP.Extensions.AttributeComposite;
using lilToon.URP.Extensions.CharacterShadow;
using lilToon.URP.Extensions.CharacterSpecialization;
using lilToon.URP.Extensions.GeometryData;
using lilToon.URP.Extensions.ObjectBuffer;
using lilToon.URP.Extensions.PostProcessing;
using Object = UnityEngine.Object;

namespace lilToon.URP.Extensions.Tests
{
    public sealed class ObjectSelectionRegressionTests
    {
        readonly List<GameObject> objects = new List<GameObject>();
        GameObject Create(string name)
        {
            var go = new GameObject(name); objects.Add(go); return go;
        }
        static uint Identity(Renderer renderer) => HoGeometryRendererBinding.GetManagedValue(renderer) & 0xffffu;
        static bool Member(Renderer renderer, string name) => HoObjectBufferRegistry.IsSelectionMember(Identity(renderer), HoObjectBufferRegistry.GetSelectionId(name));

        [TearDown]
        public void TearDown()
        {
            for (int i = objects.Count - 1; i >= 0; i--) Object.DestroyImmediate(objects[i]);
            objects.Clear();
            HoObjectBufferRegistry.EnsureBuilt();
        }

        [Test]
        public void SelectionsOverlapAcrossMasksAndCleanUpWithoutChangingIdentities()
        {
            var a = Create("A").AddComponent<MeshRenderer>();
            var b = Create("B").AddComponent<MeshRenderer>();
            var c = Create("C").AddComponent<SkinnedMeshRenderer>();
            var owner = Create("Owner").AddComponent<HoObjectBufferGroup>();
            var other = Create("Other").AddComponent<HoObjectBufferGroup>();
            owner.useExplicitSurfaceScope = true; owner.surfaceScope = new Object[] { a, b };
            other.useExplicitSurfaceScope = true; other.surfaceScope = new Object[] { c };
            var x = new HoObjectBufferSelectionEntry { name="Selection subset X", sharedName = "Selection subset X", renderers=new Object[]{a,c} };
            owner.selections.Add(x);
            owner.selections.Add(new HoObjectBufferSelectionEntry { name="Selection subset Y", sharedName = "Selection subset Y", renderers=new Object[]{a,b} });
            owner.Apply();
            uint identityA = Identity(a), identityB = Identity(b);
            Assert.That(identityA, Is.Not.Zero.And.Not.EqualTo(identityB));
            Assert.That(HoObjectBufferRegistry.GetGroupId(Identity(c)), Is.EqualTo((uint)other.groupId));
            Assert.That(Member(a,x.name), Is.True); Assert.That(Member(b,x.name), Is.False); Assert.That(Member(c,x.name), Is.True);
            Assert.That(Member(a,"Selection subset Y") && Member(b,"Selection subset Y"), Is.True);
            x.renderers = new Object[]{b}; owner.Apply();
            Assert.That(Member(a,x.name), Is.False); Assert.That(Member(b,x.name), Is.True); Assert.That(Member(c,x.name), Is.False);
            owner.selections.Clear(); owner.Apply();
            Assert.That(Identity(a), Is.EqualTo(identityA)); Assert.That(Identity(b), Is.EqualTo(identityB));
            Assert.That(HoObjectBufferRegistry.GetSelectionId(x.name), Is.Zero);
        }

        [Test]
        public void SelectionExpansionPreservesRegisteredSurfacesAndGeometrySlot()
        {
            var root = Create("Selection root"); var child = Create("Selection child"); child.transform.SetParent(root.transform);
            var a = root.AddComponent<MeshRenderer>(); var b = child.AddComponent<MeshRenderer>();
            var owner = Create("Selection only owner").AddComponent<HoObjectBufferGroup>();
            var entry = new HoObjectBufferSelectionEntry { name="Selection children", sharedName = "Selection children", renderers=new Object[]{root}, includeChildren=false };
            owner.useExplicitSurfaceScope = true; owner.surfaceScope = new Object[] { root };
            owner.selections.Add(entry);
            object lease = new object();
            var acquire = typeof(HoGeometryRendererBinding).GetMethod("Acquire",BindingFlags.Static|BindingFlags.NonPublic);
            var release = typeof(HoGeometryRendererBinding).GetMethod("Release",BindingFlags.Static|BindingFlags.NonPublic);
            uint slot = (uint)acquire.Invoke(null,new object[]{a,lease});
            try
            {
                owner.Apply(); Assert.That(Member(a,entry.name), Is.True); Assert.That(Member(b, entry.name), Is.False);
                Assert.That(HoGeometryRendererBinding.GetManagedValue(a) >> 16, Is.EqualTo(slot));
                entry.includeChildren = true; owner.Apply(); Assert.That(Member(b,entry.name), Is.True);
                owner.enabled = false; HoObjectBufferRegistry.EnsureBuilt();
                Assert.That(Identity(a), Is.Zero); Assert.That(Identity(b), Is.Zero);
                Assert.That(HoGeometryRendererBinding.GetManagedValue(a) >> 16, Is.EqualTo(slot));
            }
            finally { release.Invoke(null,new object[]{lease}); }
        }

        [Test]
        public void SameNamedDeclarationsUnionAndTypedQueriesUseIdentityWithoutSemanticLanes()
        {
            var a = Create("Union A").AddComponent<MeshRenderer>(); var b = Create("Union B").AddComponent<MeshRenderer>();
            var owner = Create("Union owner").AddComponent<HoObjectBufferGroup>();
            var other = Create("Union other").AddComponent<HoObjectBufferGroup>();
            owner.useExplicitSurfaceScope = other.useExplicitSurfaceScope = true;
            owner.surfaceScope = new Object[]{a}; other.surfaceScope = new Object[]{b};
            const string name = "Selection union";
            owner.selections.Add(new HoObjectBufferSelectionEntry { name=name, sharedName = name,renderers=new Object[]{a} });
            other.selections.Add(new HoObjectBufferSelectionEntry { name=name, sharedName = name,renderers=new Object[]{b} }); owner.Apply();
            Assert.That(Member(a,name) && Member(b,name), Is.True);
            var query = HoACQueryDescriptor.Resolve(HoACQueryKind.SelectionGroup,name,0,HoACMaskDomain.Screen);
            Assert.That(query.IsValid && query.NeedsIdentity, Is.True);
            Assert.That(query.NeedsSelection, Is.False, "Custom groups do not allocate the eight semantic lanes");
            Assert.That(HoACQueryDescriptor.Resolve(HoACQueryKind.SelectionGroup,"missing",0,HoACMaskDomain.Screen).IsValid, Is.False);
        }

        [Test]
        public void CachedConsumerResolvesNamesAgainWhenRegistryIdsChange()
        {
            var owner = Create("Query cache owner").AddComponent<HoObjectBufferGroup>();
            owner.selections.Add(new HoObjectBufferSelectionEntry { name="Cached selection", sharedName = "Cached selection" }); owner.Apply();
            var layer = new ScreenProcessLayer { maskSource=HoACQueryKind.SelectionGroup,maskSemanticName="Cached selection" };
            var resolve = typeof(ScreenProcessLayer).GetMethod("ResolveMaskQuery",BindingFlags.Instance|BindingFlags.NonPublic);
            var before = (HoACQueryDescriptor)resolve.Invoke(layer,null);
            Assert.That(HoACDebugCatalog.Resolve(HoACDebugCategory.SelectionGroups,layer.maskSemanticName).Value,Is.EqualTo(before.Value));
            owner.selections.Insert(0,new HoObjectBufferSelectionEntry { name="Earlier selection", sharedName = "Earlier selection" }); owner.Apply();
            var after = (HoACQueryDescriptor)resolve.Invoke(layer,null);
            Assert.That(after.Value,Is.Not.EqualTo(before.Value));
            Assert.That(after.Value,Is.EqualTo((int)HoObjectBufferRegistry.GetSelectionId(layer.maskSemanticName)));
            Assert.That(HoACDebugCatalog.Resolve(HoACDebugCategory.SelectionGroups,layer.maskSemanticName).Value,Is.EqualTo(after.Value),"Legend cache follows registry revisions");
            owner.selections.RemoveAt(1); owner.Apply();
            Assert.That(((HoACQueryDescriptor)resolve.Invoke(layer,null)).IsValid,Is.False,"Deleted group must not reuse another group's numeric ID");
            Assert.That(HoACDebugCatalog.Resolve(HoACDebugCategory.SelectionGroups,layer.maskSemanticName).IsValid,Is.False);
        }

        [Test]
        public void SurfaceCapacityExcludesUnregisteredRowsWithoutExpandingMembership()
        {
            var owner = Create("Full mask").AddComponent<HoObjectBufferGroup>();
            var surfaces = new Renderer[257];
            for (int i = 0; i < surfaces.Length; i++)
            {
                surfaces[i] = Create("Surface " + i).AddComponent<MeshRenderer>();
                surfaces[i].transform.SetParent(owner.transform);
            }
            var selected = new HoObjectBufferSelectionEntry { name = "Target", sharedName = "Target", renderers = surfaces };
            owner.selections.Add(selected);
            LogAssert.Expect(LogType.Warning, new Regex("表面登记超过容量"));
            owner.Apply();
            var registered = new List<Renderer>();
            owner.GetAssignedRenderers(registered);
            Assert.That(registered.Count, Is.EqualTo(256));
            foreach (var surface in surfaces)
                Assert.That(Member(surface, selected.sharedName), Is.EqualTo(Identity(surface) != 0));
            owner.enabled = false;
        }

        [Test]
        public void NamedMembershipExceedsTheFormerByteLimit()
        {
            var a = Create("Many groups renderer").AddComponent<MeshRenderer>();
            var owner = Create("Many groups owner").AddComponent<HoObjectBufferGroup>();
            owner.useExplicitSurfaceScope = true; owner.surfaceScope = new Object[] { a };
            const int selectionCount = 600;
            for (int i = 0; i < selectionCount; i++)
                owner.selections.Add(new HoObjectBufferSelectionEntry { name = "mask " + i, sharedName = "mask " + i, renderers = i % 2 == 0 ? new Object[] { a } : null });
            owner.Apply();
            Assert.That(HoObjectBufferRegistry.GetSelectionId("mask 599"), Is.GreaterThan(255u));
            for (int i = 0; i < selectionCount; i++)
                Assert.That(Member(a, "mask " + i), Is.EqualTo(i % 2 == 0), "Selection " + i);
        }

        [Test]
        public void SelectionEditsPreserveStableSurfaceIdentity()
        {
            var a = Create("Stable surface A").AddComponent<MeshRenderer>();
            var b = Create("Stable surface B").AddComponent<MeshRenderer>();
            var owner = Create("Stable owner").AddComponent<HoObjectBufferGroup>();
            owner.useExplicitSurfaceScope = true; owner.surfaceScope = new Object[] { a, b };
            owner.Apply();
            uint identityA = Identity(a), identityB = Identity(b);
            Assert.That(identityA, Is.Not.Zero.And.Not.EqualTo(identityB));

            var x = new HoObjectBufferSelectionEntry { name = "Stable X", sharedName = "Stable X", renderers = new Object[] { a } };
            var y = new HoObjectBufferSelectionEntry { name = "Stable Y", sharedName = "Stable Y", renderers = new Object[] { a, b } };
            owner.selections.Add(x);
            owner.selections.Add(y);
            owner.Apply();
            Assert.That(Member(a, x.name) && Member(a, y.name) && Member(b, y.name), Is.True);
            Assert.That(Member(b, x.name), Is.False);
            owner.selections.Reverse();
            owner.Apply();
            Assert.That(Member(a, x.name) && !Member(b, x.name) && Member(b, y.name), Is.True);
            Assert.That(Identity(a), Is.EqualTo(identityA));
            Assert.That(Identity(b), Is.EqualTo(identityB));

            owner.selections.Clear();
            owner.Apply();
            Assert.That(Identity(a), Is.EqualTo(identityA));
            Assert.That(Identity(b), Is.EqualTo(identityB));
        }

        [Test]
        public void LocalSelectionsWithTheSameNameAndSourceIdStayInTheirMask()
        {
            var left = Create("Left mask").AddComponent<HoObjectBufferGroup>();
            var right = Create("Right mask").AddComponent<HoObjectBufferGroup>();
            var a = Create("A").AddComponent<MeshRenderer>(); a.transform.SetParent(left.transform);
            var b = Create("B").AddComponent<MeshRenderer>(); b.transform.SetParent(right.transform);
            left.selections.Add(new HoObjectBufferSelectionEntry { name = "表面", localId = "same", renderers = new Object[] { a } });
            right.selections.Add(new HoObjectBufferSelectionEntry { name = "表面", localId = "same", renderers = new Object[] { b } });
            left.Apply();
            uint leftId = HoObjectBufferRegistry.GetSelectionId(left, "same");
            uint rightId = HoObjectBufferRegistry.GetSelectionId(right, "same");
            Assert.That(leftId, Is.Not.Zero.And.Not.EqualTo(rightId));
            Assert.That(HoObjectBufferRegistry.IsSelectionMember(Identity(a), leftId), Is.True);
            Assert.That(HoObjectBufferRegistry.IsSelectionMember(Identity(b), leftId), Is.False);
            Assert.That(HoObjectBufferRegistry.IsSelectionMember(Identity(b), rightId), Is.True);
        }

        [Test]
        public void AddingAnUnregisteredSurfaceToASelectionDoesNotAssignAnIdentity()
        {
            var owner = Create("Selection owner").AddComponent<HoObjectBufferGroup>();
            var outside = Create("Outside").AddComponent<MeshRenderer>();
            owner.selections.Add(new HoObjectBufferSelectionEntry { name = "Shared", sharedName = "Outside", localId = "outside", renderers = new Object[] { outside } });
            owner.Apply();
            Assert.That(Identity(outside), Is.Zero);

            var registration = outside.gameObject.AddComponent<HoObjectBufferGroup>();
            registration.Apply();
            uint registered = Identity(outside);
            Assert.That(registered, Is.Not.Zero);
            Assert.That(Member(outside, "Outside"), Is.True);
            owner.selections.Clear();
            owner.Apply();
            Assert.That(Identity(outside), Is.EqualTo(registered));
        }

        [Test]
        public void NamedReceiverRequiresAnExplicitSelectionWithoutInspectorInteraction()
        {
            var root = Create("Named receiver");
            var group = root.AddComponent<HoObjectBufferGroup>();
            var a = Create("Included").AddComponent<MeshRenderer>(); a.transform.SetParent(root.transform);
            var b = Create("Other").AddComponent<MeshRenderer>(); b.transform.SetParent(root.transform);
            group.selections.Add(new HoObjectBufferSelectionEntry { name = "Receiver", localId = "receiver", renderers = new Object[] { a } });
            var shadow = root.AddComponent<HoCharacterShadow>();
            shadow.objectGroup = group;
            group.Apply();
            var receivers = new List<Renderer>();
            shadow.GetReceiverRenderers(receivers);
            Assert.That(receivers, Is.Empty);
            shadow.receiverSelectionIds.Add("receiver");
            shadow.GetReceiverRenderers(receivers);
            Assert.That(receivers, Is.EqualTo(new[] { a }));
        }

        [Test]
        public void SpecializationReadsExplicitRegionsWithoutTagsOrNamedIdentitySlots()
        {
            var root = Create("Specialization mask");
            var group = root.AddComponent<HoObjectBufferGroup>();
            var a = Create("Source").AddComponent<MeshRenderer>(); a.transform.SetParent(root.transform);
            var b = Create("Receiver").AddComponent<MeshRenderer>(); b.transform.SetParent(root.transform);
            group.selections.Add(new HoObjectBufferSelectionEntry { name = "Source", localId = "source", renderers = new Object[] { a } });
            group.selections.Add(new HoObjectBufferSelectionEntry { name = "Receiver", localId = "receiver", renderers = new Object[] { b } });
            var regions = root.AddComponent<HoCharacterSpecializationRegions>();
            regions.objectGroup = group;
            regions.face = "source";
            regions.frontHair = "receiver";
            group.Apply();
            var publication = typeof(HoACSurfaceCatalog).Assembly.GetType(
                "lilToon.URP.Extensions.AttributeComposite.HoACSurfacePublicationPass");
            var getBits = publication.GetMethod("GetSemanticBits", BindingFlags.NonPublic | BindingFlags.Static);
            uint ReadBits(Renderer renderer) => (uint)getBits.Invoke(null, new object[] { HoACSurfaceCatalog.GetSurfaceIdentity(renderer) });
            Assert.That(ReadBits(a) & 255u, Is.EqualTo(2u));
            Assert.That(ReadBits(b) & 255u, Is.EqualTo(4u));
            group.selections.Reverse();
            group.Apply();
            Assert.That(ReadBits(a) & 255u, Is.EqualTo(2u));
            Assert.That(ReadBits(b) & 255u, Is.EqualTo(4u));
            regions.enabled = false;
            Assert.That(ReadBits(a), Is.Zero, "Disabling the declaration must remove the AC projection.");
        }
    }
}
