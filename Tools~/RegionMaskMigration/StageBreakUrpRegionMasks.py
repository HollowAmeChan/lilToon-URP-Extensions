"""Stage only the Region Mask changes from a Unity batch migration."""

import argparse
from difflib import SequenceMatcher
from pathlib import Path
import re


FIELDS = {
    "3e7b9c2a5d8f4a61b0c4e7d9f2a58c77": {
        "parts", "selections", "stableSurfaceIdentities", "useExplicitSurfaceScope",
        "surfaceScope", "includeSurfaceChildren",
    },
    "d8acec2429ee4b12b72282e6cab0d4ec": {"useNamedSelections", "receiverSelectionIds"},
    "18e79e5dcee9409f9b06871826b454b7": {"useNamedSelections", "receiverSelectionIds"},
    "5f7ca398f6b174e4b9d92c65d2ca7c25": {"receiverRegion", "casterSelectionId"},
}
SPECIALIZATION = "d1b39470a198454a87d874221cb904b7"
DOCUMENT = re.compile(r"(?m)(?=^--- !u!)")
FIELD = re.compile(r"(?m)(?=^  [A-Za-z][A-Za-z0-9_]*:)")
SCRIPT = re.compile(r"^  m_Script: .*guid: ([a-f0-9]{32}),", re.MULTILINE)
FILE_ID = re.compile(r"^--- !u!\d+ &(-?\d+)(?: stripped)?$")
REFERENCE = re.compile(r"\{fileID: (-?\d+)\}")
OVERRIDE = re.compile(r"(?m)^      propertyPath: ['\"]?([^'\":\s]+)")


def read_documents(data):
    blocks = DOCUMENT.split(data.decode("utf-8-sig"))
    return {block.partition("\n")[0].rstrip("\r"): block for block in blocks}


def script_guid(block):
    match = SCRIPT.search(block)
    return match[1] if match else ""


def update_fields(original, updated, keys):
    old = FIELD.split(original)
    new = FIELD.split(updated)
    field_name = lambda block: block.partition(":")[0].strip()
    pending = {field_name(block): block for block in new[1:] if field_name(block) in keys}
    result = [old[0]]
    for block in old[1:]:
        name = field_name(block)
        if name in keys:
            result.append(pending.pop(name))
        else:
            result.append(block)
    result.extend(pending.values())
    return "".join(result)


def update_prefab_instance(original, updated, added_components):
    # Unity can refresh adjacent overrides during a scene save. Accept only new region fields
    # or links to a newly added specialization component.
    old = original.splitlines(keepends=True)
    new = updated.splitlines(keepends=True)
    region_fields = set().union(*FIELDS.values())
    result = []
    for change, a, b, c, d in SequenceMatcher(None, old, new, autojunk=False).get_opcodes():
        changed = "".join(new[c:d])
        properties = OVERRIDE.findall(changed)
        component_links = re.findall(r"addedObject: \{fileID: (-?\d+)\}", changed)
        if change == "insert" and (
            properties and all(name.split(".")[0] in region_fields for name in properties)
            or component_links and all(link in added_components for link in component_links)
        ):
            result.append(changed)
        elif change == "equal":
            result.extend(old[a:b])
        else:
            raise ValueError("Review unexpected prefab-instance edits before staging.")
    return "".join(result)


def merge(original, updated):
    old = read_documents(original)
    updated = updated.replace(b"\r\n", b"\n")
    if original.partition(b"\n")[0].endswith(b"\r"):
        updated = updated.replace(b"\n", b"\r\n")
    new = read_documents(updated)
    added = {key: block for key, block in new.items() if key not in old}
    components = {FILE_ID.fullmatch(key)[1] for key, block in added.items()
                  if script_guid(block) == SPECIALIZATION}
    changed = {}
    for key, block in old.items():
        if key not in new or block == new[key]:
            continue
        updated_block = new[key]
        guid = script_guid(block)
        if guid in FIELDS:
            changed[key] = update_fields(block, updated_block, FIELDS[guid])
        elif key.startswith("--- !u!1001 "):
            changed[key] = update_prefab_instance(block, updated_block, components)
        elif key.startswith("--- !u!1 ") and components:
            fields = update_fields(block, updated_block, {"m_Component"})
            if set(REFERENCE.findall(fields)) - set(REFERENCE.findall(block)) <= components:
                changed[key] = fields

    references = {ref for block in changed.values() for ref in REFERENCE.findall(block)}
    additions = {}
    for key, block in added.items():
        file_id = FILE_ID.fullmatch(key)[1]
        if file_id in references:
            if file_id not in components and not key.endswith(" stripped"):
                raise ValueError(f"Unexpected referenced document {key}")
            additions[key] = block
    if not components <= references:
        raise ValueError("A specialization component is missing its attachment.")

    # Added stripped documents are normally Renderer references. Check that their parent
    # PrefabInstances and other local references can be resolved in the staged asset.
    published_ids = {match[1] for key in old.keys() | additions.keys()
                     if (match := FILE_ID.fullmatch(key))} | {"0"}
    for block in (*changed.values(), *additions.values()):
        dangling = set(REFERENCE.findall(block)) - published_ids
        if dangling:
            raise ValueError(f"Unresolved local references: {sorted(dangling)}")

    merged = "".join(changed.get(key, block) for key, block in old.items()) + "".join(additions.values())
    return (b"\xef\xbb\xbf" if original.startswith(b"\xef\xbb\xbf") else b"") + merged.encode("utf-8")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--migrated", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("reports", type=Path, nargs="+")
    args = parser.parse_args()
    if args.output.resolve() in (args.project.resolve(), args.migrated.resolve()):
        parser.error("Provide a separate staging directory.")
    paths = {Path(line) for report in args.reports for line in report.read_text(encoding="utf-8-sig").splitlines()}
    count = 0
    for path in sorted(paths):
        if not path.parts or path.parts[0] != "Assets" or ".." in path.parts or path.suffix not in (".unity", ".prefab"):
            raise ValueError(f"Unexpected migration path {path}")
        before = (args.project / path).read_bytes()
        after = (args.migrated / path).read_bytes()
        try:
            staged = merge(before, after)
        except ValueError as error:
            raise ValueError(f"{path}: {error}") from error
        destination = args.output / path
        destination.parent.mkdir(parents=True, exist_ok=True)
        destination.write_bytes(staged)
        count += staged != before
    print(f"Staged {count} changes in {len(paths)} assets.")


if __name__ == "__main__":
    main()
