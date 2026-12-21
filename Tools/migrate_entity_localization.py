"""Move direct Chinese entity text to paired Chinese and English Fluent files.

Requires PyYAML and fluent.syntax. Defaults to a read-only 1% pilot. Only
entities with recoverable English for every translated field are migrated.
"""

import argparse
import copy
import csv
import hashlib
import json
import math
import re
import subprocess
from collections import Counter, defaultdict
from pathlib import Path

import yaml
from fluent.syntax import FluentParser, FluentSerializer, ast
from yaml.nodes import MappingNode, ScalarNode, SequenceNode


ROOT = Path(__file__).resolve().parents[1]
BASE = "7d36ce542f28a01f61c04a6a76656dbbc7d86edd"
RESOURCE_ROOTS = (
    "Resources",
    "Content.CMU/Resources",
    "Content.CMU/NuclearWar/Resources",
    "Content.CMU/ArmoredWarfare/Resources",
)
RESOURCE_NAMES = dict(zip(RESOURCE_ROOTS, ("base", "cmu", "nuclear-war", "armored-warfare")))
FIELDS = {"name": "", "description": ".desc", "suffix": ".suffix"}
HAN = re.compile(r"[\u3400-\u9fff\uf900-\ufaff]")
MESSAGE = re.compile(r"(?m)^\ufeff?(ent-[A-Za-z0-9_-]+)\s*=")
PILOT_FIRST = {"RMCWeaponFlamerSpec", "RMCBackpackBroiler", "RMCBackpackBroilerUPP"}
LOADER = getattr(yaml, "CSafeLoader", yaml.SafeLoader)


def git(*args):
    return subprocess.check_output(["git", "-C", str(ROOT), *args])


def tracked_files():
    directories = [f"{root}/Prototypes" for root in RESOURCE_ROOTS]
    paths = git("ls-files", "-z", "--", *directories).decode().split("\0")
    return [path for path in paths if path and Path(ROOT / path).is_file()]


class HistoricalFiles:
    def __init__(self, revision):
        self.revision = revision
        self.process = subprocess.Popen(
            ["git", "-C", str(ROOT), "cat-file", "--batch"],
            stdin=subprocess.PIPE, stdout=subprocess.PIPE,
        )

    def read(self, path, revision=None):
        request = f"{revision or self.revision}:{path}\n".encode()
        self.process.stdin.write(request)
        self.process.stdin.flush()
        header = self.process.stdout.readline().split()
        if header[-1:] == [b"missing"]:
            return None
        size = int(header[-1])
        data = self.process.stdout.read(size)
        self.process.stdout.read(1)
        return data.decode("utf-8")

    def close(self):
        self.process.stdin.close()
        self.process.stdout.close()
        self.process.wait()


def entity_nodes(text):
    """Return the explicit YAML fields, without rewriting other YAML or comments."""
    result = {}
    for document in yaml.compose_all(text, Loader=LOADER):
        if not isinstance(document, SequenceNode):
            continue
        for item in document.value:
            if not isinstance(item, MappingNode):
                continue
            fields = {key.value: value for key, value in item.value if isinstance(key, ScalarNode)}
            if not isinstance(fields.get("type"), ScalarNode) or fields["type"].value != "entity":
                continue
            if not isinstance(fields.get("id"), ScalarNode):
                continue
            entity_id = fields["id"].value
            if entity_id in result:
                result[entity_id] = None
            else:
                result[entity_id] = fields
    return result


def translated_fields(fields):
    return {
        key: fields[key]
        for key in FIELDS
        if isinstance(fields.get(key), ScalarNode) and HAN.search(fields[key].value)
    }


def resource_root(path):
    return path.split("/Prototypes/", 1)[0]


def locale_path(prototype_path, language):
    root, relative = prototype_path.split("/Prototypes/", 1)
    return f"{root}/Locale/{language}/prototypes/{Path(relative).with_suffix('.ftl').as_posix()}"


def literal(text):
    # Fluent string literals preserve braces, markup, leading spaces and line breaks.
    value = text.replace("\\", "\\\\").replace('"', '\\"').replace("\r", "\\u000D").replace("\n", "\\u000A").replace("\t", "\\u0009")
    return '{ "' + value + '" }'


def make_message(entity_id, fields):
    lines = [f"ent-{entity_id} =" + (" " + literal(fields["name"]) if "name" in fields else "")]
    for key in ("description", "suffix"):
        if key in fields:
            lines.append(f"    {FIELDS[key]} = {literal(fields[key])}")
    return "\n".join(lines) + "\n"


def fluent_messages(text, path):
    resource = FluentParser().parse(text)
    if any(isinstance(item, ast.Junk) for item in resource.body):
        raise ValueError(f"Invalid Fluent data in {path}")
    messages = {}
    for item in resource.body:
        if not isinstance(item, ast.Message):
            continue
        if item.id.name in messages:
            raise ValueError(f"Duplicate Fluent key {item.id.name} in {path}")
        attrs = [attr.id.name for attr in item.attributes]
        if len(attrs) != len(set(attrs)):
            raise ValueError(f"Duplicate Fluent attribute for {item.id.name} in {path}")
        messages[item.id.name] = item
    return messages


def message_schema(messages):
    return {key: (item.value is not None, sorted(attr.id.name for attr in item.attributes))
            for key, item in messages.items()}


def canonical_locale_pair_paths(proto_path):
    """Match existing on-disk directory casing in both languages when available."""
    root = resource_root(proto_path)
    relative = locale_path(proto_path, "en-US").split("/Locale/en-US/", 1)[1]
    locations = {language: ROOT / root / "Locale" / language for language in ("en-US", "zh-CN")}
    for part in Path(relative).parts:
        existing_names = set()
        for location in locations.values():
            candidate = location / part
            if candidate.exists():
                existing_names.add(candidate.resolve().name)
            elif location.is_dir():
                existing_names.update(child.name for child in location.iterdir() if child.name.casefold() == part.casefold())
        if len(existing_names) > 1:
            raise ValueError(f"Existing locale paths differ in casing for {proto_path}: {sorted(existing_names)}")
        actual = next(iter(existing_names)) if existing_names else part
        if actual.casefold() != part.casefold():
            raise ValueError(f"Unexpected locale path for {proto_path}: {actual}")
        locations = {language: location / actual for language, location in locations.items()}
    return {language: location.relative_to(ROOT).as_posix() for language, location in locations.items()}


def existing_locale_pair(proto_path):
    paths = canonical_locale_pair_paths(proto_path)
    previous = {}
    for language, path in paths.items():
        relative = path.split("/Locale/", 1)[1]
        for root in RESOURCE_ROOTS:
            if root != resource_root(proto_path) and (ROOT / root / "Locale" / relative).exists():
                raise ValueError(f"Locale path already exists in another resource mount: {relative}")
        file = ROOT / path
        previous[language] = file.read_text(encoding="utf-8") if file.exists() else ""
    before = {language: fluent_messages(text, paths[language]) for language, text in previous.items()}
    if message_schema(before["en-US"]) != message_schema(before["zh-CN"]):
        raise ValueError(f"Existing locale files are not paired for {proto_path}")
    return paths, previous


def paired_locale_output(messages):
    """Plan matching en-US/zh-CN files, preserving the prototype's relative path."""
    output = {}
    virtual_paths = set()
    for proto_path, entries in messages.items():
        paths, previous = existing_locale_pair(proto_path)
        for language, path in paths.items():
            relative = path.split("/Locale/", 1)[1]
            virtual_path = relative.casefold()
            if virtual_path in virtual_paths:
                raise ValueError(f"Locale path conflicts across resource mounts: {relative}")
            virtual_paths.add(virtual_path)
        schemas = {}
        for language, path in paths.items():
            old_text = previous[language].rstrip()
            text = (old_text + "\n\n" if old_text else "") + "\n".join(entries[language])
            schemas[language] = message_schema(fluent_messages(text, path))
            output[path] = text
        if schemas["en-US"] != schemas["zh-CN"]:
            raise ValueError(f"Mismatched Fluent keys for {proto_path}")
    return output


def write_changes(output, obsolete=()):
    """Restore already-written files if applying the validated plan fails."""
    originals = {path: (ROOT / path).read_bytes() if (ROOT / path).exists() else None
                 for path in (*output, *obsolete)}
    changed = []
    try:
        for path, contents in output.items():
            file = ROOT / path
            file.parent.mkdir(parents=True, exist_ok=True)
            changed.append(path)
            file.write_bytes(contents.encode("utf-8"))
        for path in obsolete:
            changed.append(path)
            (ROOT / path).unlink()
    except (OSError, KeyboardInterrupt):
        for path in reversed(changed):
            file = ROOT / path
            if originals[path] is None:
                file.unlink(missing_ok=True)
            else:
                file.write_bytes(originals[path])
        raise


def migrated_text(message):
    """Read the literal-only entity messages written by the original pilot."""
    def read(pattern):
        if len(pattern.elements) != 1 or not isinstance(pattern.elements[0], ast.Placeable):
            raise ValueError(f"Unsupported migrated message: {message.id.name}")
        expression = pattern.elements[0].expression
        if not isinstance(expression, ast.StringLiteral):
            raise ValueError(f"Unsupported migrated message: {message.id.name}")
        return json.loads('"' + expression.value + '"')

    fields = {"name": read(message.value)} if message.value is not None else {}
    attribute_fields = {"desc": "description", "suffix": "suffix"}
    for attr in message.attributes:
        fields[attribute_fields[attr.id.name]] = read(attr.value)
    return fields


def reorganize_existing(apply):
    """Replace only the old aggregate pilot files with paired per-prototype files."""
    obsolete = []
    chinese = {}
    source_roots = {}
    for root, name in RESOURCE_NAMES.items():
        path = f"{root}/Locale/zh-CN/migrated-entities-{name}.ftl"
        file = ROOT / path
        if not file.exists():
            continue
        obsolete.append(path)
        for key, message in fluent_messages(file.read_text(encoding="utf-8"), path).items():
            if not key.startswith("ent-") or key.removeprefix("ent-") in chinese:
                raise ValueError(f"Unexpected or duplicate pilot key: {key}")
            entity_id = key.removeprefix("ent-")
            chinese[entity_id] = migrated_text(message)
            source_roots[entity_id] = root

    if not chinese:
        print("No aggregate pilot files to reorganize.")
        return

    roots = [f"{root}/Prototypes" for root in RESOURCE_ROOTS]
    search = subprocess.run(["git", "-C", str(ROOT), "grep", "-l", "-z", "-F", "-f", "-", "--", *roots],
                            input="\n".join(chinese).encode() + b"\n", stdout=subprocess.PIPE, check=True)
    matched = {}
    messages = defaultdict(lambda: {"en-US": [], "zh-CN": []})
    for path in search.stdout.decode().split("\0"):
        if not path.endswith(".yml"):
            continue
        source = (ROOT / path).read_bytes().decode("utf-8")
        for entity_id, fields in entity_nodes(source).items():
            if entity_id not in chinese or source_roots[entity_id] != resource_root(path):
                continue
            if not fields or entity_id in matched:
                raise ValueError(f"Ambiguous pilot prototype: {entity_id}")
            english = {}
            for key in chinese[entity_id]:
                node = fields.get(key)
                if not isinstance(node, ScalarNode) or HAN.search(node.value):
                    raise ValueError(f"Missing restored source text: {entity_id}.{key}")
                english[key] = node.value
            matched[entity_id] = path
            messages[path]["en-US"].append(make_message(entity_id, english))
            messages[path]["zh-CN"].append(make_message(entity_id, chinese[entity_id]))

    if matched.keys() != chinese.keys():
        raise ValueError(f"Could not locate pilot entities: {sorted(chinese.keys() - matched.keys())}")
    output = paired_locale_output(messages)
    if apply:
        write_changes(output, obsolete)
    print(f"{'Reorganized' if apply else 'Validated'} {len(chinese)} existing entities into "
          f"{len(messages)} locale file pairs ({len(output)} files). No prototypes were changed.")


def ftl_patterns(message):
    patterns = {"name": message.value} if message.value is not None else {}
    patterns.update(("." + attr.id.name, attr.value) for attr in message.attributes)
    return patterns


def ftl_has_chinese(pattern, source):
    return bool(HAN.search(source[pattern.span.start:pattern.span.end]))


def ftl_definitions(resource):
    definitions = {}
    for item in resource.body:
        if isinstance(item, (ast.Message, ast.Term)):
            name = ("-" if isinstance(item, ast.Term) else "") + item.id.name
            definitions[name] = set(ftl_patterns(item))
    return definitions


def ftl_references(node):
    if isinstance(node, (ast.MessageReference, ast.TermReference)):
        name = ("-" if isinstance(node, ast.TermReference) else "") + node.id.name
        yield name, "." + node.attribute.name if node.attribute else "name"
    if isinstance(node, ast.BaseNode):
        for field, value in vars(node).items():
            if field != "span":
                yield from ftl_references(value)
    elif isinstance(node, list):
        for value in node:
            yield from ftl_references(value)


def trim_removed_message_gap(before, after):
    """Keep the original EOF newline style when a last message is moved."""
    original = re.search(r"(?:\r?\n[ \t]*)*$", before).group()
    trailing = re.search(r"(?:\r?\n[ \t]*)*$", after)
    if trailing.group().count("\n") > original.count("\n"):
        return after[:trailing.start()] + original
    return after


def find_entity_prototypes(entity_ids):
    roots = [f"{root}/Prototypes" for root in RESOURCE_ROOTS]
    patterns = [f"id: {quote}{entity_id}{quote}" for entity_id in entity_ids for quote in ("", '"', "'")]
    result = subprocess.run(["git", "-C", str(ROOT), "grep", "-l", "-z", "-F", "-f", "-", "--", *roots],
                            input=("\n".join(patterns) + "\n").encode(), stdout=subprocess.PIPE, check=False)
    if result.returncode not in (0, 1):
        result.check_returncode()
    matches = defaultdict(list)
    wanted = set(entity_ids)
    for path in result.stdout.decode().split("\0"):
        if not path.endswith(".yml"):
            continue
        try:
            nodes = entity_nodes((ROOT / path).read_bytes().decode("utf-8"))
        except yaml.YAMLError:
            continue
        for entity_id in wanted & nodes.keys():
            matches[entity_id].append((path, nodes[entity_id]))
    return matches


def translation_revisions():
    commits = git("log", "--all", "--format=%H", "--grep=Translate.*Chinese", "--grep=汉化").decode().splitlines()
    revisions = [f"{commit}^" for commit in commits]
    return list(dict.fromkeys([*revisions, BASE]))


def migrate_existing_ftl(apply, report_file):
    """Move Chinese entity messages still in en-US to paired prototype locale files."""
    parser = FluentParser()
    serializer = FluentSerializer()
    zh_definitions = {}
    for root in RESOURCE_ROOTS:
        for file in (ROOT / root / "Locale/zh-CN").rglob("*.ftl"):
            zh_definitions.update(ftl_definitions(parser.parse(file.read_text(encoding="utf-8"))))

    candidates = defaultdict(list)
    en_counts = defaultdict(int)
    sources = {}
    for root in RESOURCE_ROOTS:
        for file in (ROOT / root / "Locale/en-US").rglob("*.ftl"):
            source = file.read_bytes().decode("utf-8")
            path = file.relative_to(ROOT).as_posix()
            for item in parser.parse(source).body:
                if not isinstance(item, ast.Message) or not item.id.name.startswith("ent-"):
                    continue
                key = item.id.name
                en_counts[key] += 1
                if key not in zh_definitions and HAN.search(source[item.span.start:item.span.end]):
                    candidates[key].append((path, item))
                    sources[path] = source

    entity_ids = {key.removeprefix("ent-") for key in candidates}
    entity_ids.update(entity_id.removesuffix("-desc") for entity_id in tuple(entity_ids) if entity_id.endswith("-desc"))
    prototypes = find_entity_prototypes(entity_ids)
    unresolved = {}
    plans = {}
    provenance = {}

    def keep(key, reason):
        entity_id = key.removeprefix("ent-")
        matches = prototypes.get(entity_id, []) or prototypes.get(entity_id.removesuffix("-desc"), [])
        unresolved[key] = {"reason": reason, "paths": [path for path, _ in candidates[key]],
                           "prototype_paths": [path for path, _ in matches]}

    revisions = translation_revisions()
    history = HistoricalFiles(BASE)
    historical_ftl = {}
    historical_prototypes = {}
    path_history = {}

    def history_revisions(path):
        if path not in path_history:
            path_history[path] = git("log", "--format=%H", "HEAD", "--", path).decode().splitlines()
        return path_history[path]

    def old_ftl(path, revision):
        key = revision, path
        if key not in historical_ftl:
            source = history.read(path, revision)
            messages = {} if source is None else {
                item.id.name: item for item in parser.parse(source).body if isinstance(item, ast.Message)
            }
            historical_ftl[key] = source, messages
        return historical_ftl[key]

    def old_prototype(path, revision):
        key = revision, path
        if key not in historical_prototypes:
            source = history.read(path, revision)
            try:
                historical_prototypes[key] = entity_nodes(source) if source is not None else {}
            except yaml.YAMLError:
                historical_prototypes[key] = {}
        return historical_prototypes[key]

    try:
        for key, entries in candidates.items():
            if len(entries) != 1 or en_counts[key] != 1:
                keep(key, "Duplicate English FTL entity key")
                continue
            source_path, chinese = entries[0]
            attributes = [attr.id.name for attr in chinese.attributes]
            if len(attributes) != len(set(attributes)):
                keep(key, "Existing FTL message has duplicate attributes")
                continue
            entity_id = key.removeprefix("ent-")
            matches = prototypes.get(entity_id, [])
            auxiliary_description = False
            # Some older locale files use separate ent-ID-desc messages instead
            # of .desc attributes. Keep their original key, but pair them beside
            # the corresponding entity when the same source file establishes it.
            if not matches and entity_id.endswith("-desc"):
                primary_id = entity_id.removesuffix("-desc")
                primary_key = f"ent-{primary_id}"
                if any(isinstance(item, ast.Message) and item.id.name == primary_key
                       for item in parser.parse(sources[source_path]).body):
                    matches = prototypes.get(primary_id, [])
                    if len(matches) == 1:
                        entity_id = primary_id
                        auxiliary_description = True
            if len(matches) != 1 or matches[0][1] is None:
                keep(key, "No unique current prototype for this entity key")
                continue
            prototype_path, prototype = matches[0]
            loc = prototype.get("localizationId")
            if isinstance(loc, ScalarNode) and loc.value != f"ent-{entity_id}":
                keep(key, "Prototype has a different custom localization key")
                continue
            try:
                existing_locale_pair(prototype_path)
            except (ValueError, OSError) as exc:
                keep(key, str(exc))
                continue

            chinese_fields = {field for field, pattern in ftl_patterns(chinese).items()
                              if ftl_has_chinese(pattern, sources[source_path])}
            if not chinese_fields:
                keep(key, "Chinese text occurs only in a comment")
                continue

            recovered = {}
            evidence = {}
            # Prefer the original FTL in the parent of a translation commit, then
            # search this file's actual history for translated fields not yet found.
            def recover_ftl(revision, path):
                source, messages = old_ftl(path, revision)
                message = messages.get(key)
                if message is None:
                    return
                attributes = [attr.id.name for attr in message.attributes]
                if len(attributes) != len(set(attributes)):
                    return
                for field, pattern in ftl_patterns(message).items():
                    if field in chinese_fields - recovered.keys() and not ftl_has_chinese(pattern, source):
                        recovered[field] = pattern
                        evidence[field] = {"revision": revision, "path": path, "kind": "ftl"}

            for revision in revisions:
                recover_ftl(revision, source_path)
                if recovered.keys() == chinese_fields:
                    break
            if recovered.keys() != chinese_fields:
                for revision in history_revisions(source_path):
                    recover_ftl(revision, source_path)
                    if recovered.keys() == chinese_fields:
                        break

            # A historical FTL may have been added after the original prototype.
            # Fall back to the direct historical YAML field only for known entity fields.
            yaml_fields = {"name": "description" if auxiliary_description else "name",
                           ".desc": "description", ".suffix": "suffix"}
            if recovered.keys() != chinese_fields:
                for revision in dict.fromkeys([*revisions, *history_revisions(prototype_path)]):
                    old = old_prototype(prototype_path, revision).get(entity_id) or {}
                    for field in (chinese_fields - recovered.keys()) & yaml_fields.keys():
                        node = old.get(yaml_fields[field])
                        if not isinstance(node, ScalarNode) or HAN.search(node.value) or node.tag != "tag:yaml.org,2002:str":
                            continue
                        recovered[field] = parser.parse("ent-Temporary = " + literal(node.value)).body[0].value
                        evidence[field] = {"revision": revision, "path": prototype_path, "kind": "prototype"}
                    if recovered.keys() == chinese_fields:
                        break
            if recovered.keys() != chinese_fields:
                keep(key, "No historical English source for fields: " + ", ".join(sorted(chinese_fields - recovered.keys())))
                continue

            english = copy.deepcopy(chinese)
            if "name" in recovered:
                english.value = copy.deepcopy(recovered["name"])
            for attr in english.attributes:
                if "." + attr.id.name in recovered:
                    attr.value = copy.deepcopy(recovered["." + attr.id.name])
            plans[key] = (source_path, prototype_path, chinese, english)
            provenance[key] = evidence
    finally:
        history.close()

    # A message's Fluent references are resolved inside its language bundle.
    # Keep messages whose dependencies would be missing after this migration.
    while True:
        available = {**zh_definitions, **{key: set(ftl_patterns(plan[2])) for key, plan in plans.items()}}
        blocked = {}
        for key, (_, _, chinese, _) in plans.items():
            missing = [f"{ref}.{field}" for ref, field in ftl_references(chinese) if field not in available.get(ref, set())]
            if missing:
                blocked[key] = "Missing Chinese Fluent dependencies: " + ", ".join(sorted(set(missing)))
        if not blocked:
            break
        for key, reason in blocked.items():
            keep(key, reason)
            del plans[key], provenance[key]

    messages = defaultdict(lambda: {"en-US": [], "zh-CN": []})
    removals = defaultdict(dict)
    for key, (source_path, prototype_path, chinese, english) in plans.items():
        messages[prototype_path]["en-US"].append(serializer.serialize_entry(english))
        messages[prototype_path]["zh-CN"].append(serializer.serialize_entry(chinese))
        removals[source_path][key] = chinese

    output = paired_locale_output(messages)
    for key, (_, prototype_path, chinese, english) in plans.items():
        paths = canonical_locale_pair_paths(prototype_path)
        for language, expected in (("en-US", english), ("zh-CN", chinese)):
            path = paths[language]
            actual = fluent_messages(output[path], path)[key]
            if not actual.equals(expected):
                raise ValueError(f"Fluent message changed during serialization: {language}/{key}")

    obsolete = []
    for path, removed in removals.items():
        if path in output:
            raise ValueError(f"Source and destination locale file collision: {path}")
        before = sources[path]
        after = before
        for entry in sorted(removed.values(), key=lambda item: item.span.start, reverse=True):
            after = after[:entry.span.start] + after[entry.span.end:]
        after = trim_removed_message_gap(before, after)
        original_entries = [item for item in parser.parse(before).body
                            if not isinstance(item, ast.Message) or item.id.name not in removed]
        updated_entries = parser.parse(after).body
        if len(original_entries) != len(updated_entries) or any(not a.equals(b) for a, b in zip(original_entries, updated_entries)):
            raise ValueError(f"Unrelated Fluent content would change during removal: {path}")
        if after.strip():
            output[path] = after
        else:
            obsolete.append(path)

    report = {"candidate_entities": len(candidates), "migrated_entities": len(plans),
              "migrated_fields": sum(len(ftl_patterns(plan[2])) for plan in plans.values()),
              "unresolved_entities": len(unresolved), "selected": sorted(plans),
              "source_files": sorted(removals), "files": sorted(output),
              "unresolved": unresolved, "historical_sources": provenance}
    if apply:
        write_changes(output, obsolete)
    if report_file:
        report_file.parent.mkdir(parents=True, exist_ok=True)
        report_file.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({key: value for key, value in report.items() if isinstance(value, int)}, indent=2))
    print(f"{'Applied' if apply else 'Validated'} {len(output)} files; {len(unresolved)} existing FTL entities need review.")


def resolve_ftl_text(locales, language, pattern, seen):
    """Resolve static Fluent patterns, without guessing dynamic runtime values."""
    parts = []
    for element in pattern.elements:
        if isinstance(element, ast.TextElement):
            parts.append(element.value)
            continue
        expression = element.expression
        if isinstance(expression, ast.StringLiteral):
            try:
                parts.append(json.loads('"' + expression.value + '"'))
            except ValueError:
                return None
        elif isinstance(expression, ast.NumberLiteral):
            parts.append(expression.value)
        elif isinstance(expression, (ast.MessageReference, ast.TermReference)):
            key = ("-" if isinstance(expression, ast.TermReference) else "") + expression.id.name
            field = "." + expression.attribute.name if expression.attribute else "name"
            token = key, field
            entries = locales[language].get(key, [])
            if token in seen or len(entries) != 1:
                return None
            pattern = ftl_patterns(entries[0][1]).get(field)
            if pattern is None:
                return None
            value = resolve_ftl_text(locales, language, pattern, seen | {token})
            if value is None:
                return None
            parts.append(value)
        else:
            return None
    return "".join(parts)


def scan_ftl_locales():
    parser = FluentParser()
    locales = {language: defaultdict(list) for language in ("en-US", "zh-CN")}
    sources = {}
    paired = set()
    for root in RESOURCE_ROOTS:
        for language in locales:
            for file in (ROOT / root / "Locale" / language).rglob("*.ftl"):
                source = file.read_bytes().decode("utf-8")
                path = file.relative_to(ROOT).as_posix()
                sources[path] = source
                for entry in parser.parse(source).body:
                    if not isinstance(entry, (ast.Message, ast.Term)):
                        continue
                    key = ("-" if isinstance(entry, ast.Term) else "") + entry.id.name
                    locales[language][key].append((path, entry))
                    if (language == "zh-CN" and isinstance(entry, ast.Message)
                            and file.is_relative_to(ROOT / root / "Locale/zh-CN/prototypes")):
                        paired.add(key)
    return locales, sources, paired


def translation_memory(locales, paired):
    by_value = defaultdict(lambda: defaultdict(set))
    by_field = defaultdict(lambda: defaultdict(set))
    for key in paired:
        english, chinese = locales["en-US"].get(key, []), locales["zh-CN"].get(key, [])
        if len(english) != 1 or len(chinese) != 1:
            continue
        ep, cp = ftl_patterns(english[0][1]), ftl_patterns(chinese[0][1])
        if ep.keys() != cp.keys():
            raise ValueError(f"Paired fields differ: {key}")
        for field in ep:
            source = resolve_ftl_text(locales, "en-US", ep[field], {(key, field)})
            target = resolve_ftl_text(locales, "zh-CN", cp[field], {(key, field)})
            if source and target and not HAN.search(source) and HAN.search(target):
                by_value[source][target].add(key)
                by_field[(field, source)][target].add(key)
    return by_value, by_field


def set_ftl_field(message, field, value):
    pattern = FluentParser().parse("ent-Temporary = " + literal(value)).body[0].value
    if field == "name":
        message.value = pattern
        return
    for attr in message.attributes:
        if attr.id.name == field[1:]:
            attr.value = pattern
            return
    message.attributes.append(ast.Attribute(ast.Identifier(field[1:]), pattern))


def update_ftl_messages(path, source, updates):
    parser = FluentParser()
    serializer = FluentSerializer()
    current = fluent_messages(source, path)
    replacements = []
    additions = []
    for key, message in updates.items():
        if key in current:
            old = current[key]
            if old.equals(message):
                continue
            replacements.append((old.span.start, old.span.end, serializer.serialize_entry(message).rstrip("\n")))
        else:
            additions.append(serializer.serialize_entry(message))
    after = source
    for start, end, text in sorted(replacements, reverse=True):
        after = after[:start] + text + after[end:]
    if additions:
        after = after.rstrip() + ("\n\n" if after.strip() else "") + "\n".join(additions)
    parsed = fluent_messages(after, path)
    for key, message in updates.items():
        if not parsed[key].equals(message):
            raise ValueError(f"Serialized translation differs for {key} in {path}")
    if any(not parsed[key].equals(message) for key, message in current.items() if key not in updates):
        raise ValueError(f"Unrelated FTL message changed in {path}")
    before_other = [item for item in parser.parse(source).body if not isinstance(item, ast.Message)]
    after_other = [item for item in parser.parse(after).body if not isinstance(item, ast.Message)]
    if len(before_other) != len(after_other) or any(not a.equals(b) for a, b in zip(before_other, after_other)):
        raise ValueError(f"Unrelated Fluent content changed in {path}")
    return after


def reuse_translations(apply, audit_csv, runtime_file, report_file):
    """Reuse only globally unambiguous exact English values for the same field."""
    locales, sources, paired = scan_ftl_locales()
    by_value, by_field = translation_memory(locales, paired)
    runtime = {row["ID"]: row for row in json.loads(runtime_file.read_text(encoding="utf-8"))}
    runtime_keys = Counter(row.get("CustomLocalizationID") or f"ent-{row['ID']}" for row in runtime.values())
    candidates = defaultdict(dict)
    conflicts = []
    with audit_csv.open(encoding="utf-8-sig", newline="") as handle:
        rows = csv.reader(handle)
        next(rows)
        for row in rows:
            entity_id = row[0]
            for field, value, status in (("name", row[3], row[6]), (".desc", row[4], row[7]), (".suffix", row[5], row[8])):
                if status != "无中文文字":
                    continue
                matches = by_field.get((field, value), {})
                all_matches = by_value.get(value, {})
                if len(matches) == 1 and len(all_matches) == 1:
                    translation, keys = next(iter(matches.items()))
                    candidates[entity_id][field] = (value, translation, sorted(keys)[0])
                elif len(matches) > 1 or len(all_matches) > 1:
                    conflicts.append({"entity": entity_id, "field": field, "english": value,
                                      "translations": sorted(all_matches)})

    prototype_matches = defaultdict(list)
    for path in tracked_files():
        if not path.endswith(".yml"):
            continue
        try:
            entities = entity_nodes((ROOT / path).read_bytes().decode("utf-8"))
        except yaml.YAMLError:
            continue
        for entity_id in candidates.keys() & entities.keys():
            fields = entities[entity_id]
            if fields is None:
                prototype_matches[entity_id].extend([path, path])
            elif fields["type"].tag == "tag:yaml.org,2002:str":
                prototype_matches[entity_id].append(path)

    rejected = []
    plans = {}
    preserved = defaultdict(list)
    pair_checks = {}

    def reject(entity_id, fields, reason):
        for field in fields:
            english, translation, source = candidates[entity_id][field]
            rejected.append({"entity": entity_id, "field": field, "english": english,
                             "translation": translation, "source": source, "reason": reason})

    for entity_id, matches in candidates.items():
        paths = prototype_matches.get(entity_id, [])
        if len(paths) != 1:
            reject(entity_id, matches, "No unique source prototype")
            continue
        path = paths[0]
        key = f"ent-{entity_id}"
        if runtime[entity_id].get("CustomLocalizationID") not in (None, key) or not re.fullmatch(r"[A-Za-z0-9_-]+", key):
            reject(entity_id, matches, "Custom or invalid entity localization key")
            continue
        if runtime_keys[key] > 1:
            reject(entity_id, matches, "Localization key is shared by multiple runtime entities")
            continue
        if path not in pair_checks:
            try:
                pair_checks[path] = existing_locale_pair(path)[0]
            except (OSError, ValueError) as exc:
                pair_checks[path] = str(exc)
        targets = pair_checks[path]
        if isinstance(targets, str):
            reject(entity_id, matches, targets)
            continue

        existing_en = locales["en-US"].get(key, [])
        existing_zh = locales["zh-CN"].get(key, [])
        if len(existing_en) > 1 or len(existing_zh) > 1:
            reject(entity_id, matches, "Duplicate existing FTL key")
            continue
        if any(len(entry.attributes) != len({attr.id.name for attr in entry.attributes})
               for _, entry in [*existing_en, *existing_zh]):
            reject(entity_id, matches, "Duplicate attributes in existing FTL message")
            continue
        en = copy.deepcopy(existing_en[0][1]) if existing_en else ast.Message(ast.Identifier(key))
        if existing_zh:
            if not existing_en or existing_en[0][0] != targets["en-US"] or existing_zh[0][0] != targets["zh-CN"]:
                reject(entity_id, matches, "Existing paired key is not in the canonical prototype files")
                continue
            zh = copy.deepcopy(existing_zh[0][1])
        elif existing_en:
            en_path, original_message = existing_en[0]
            if HAN.search(sources[en_path][original_message.span.start:original_message.span.end]):
                reject(entity_id, matches, "Existing unpaired English FTL already contains Chinese")
                continue
            zh = copy.deepcopy(en)
        else:
            zh = ast.Message(ast.Identifier(key))

        accepted = {}
        for field, (english, chinese, source) in matches.items():
            ep = ftl_patterns(en).get(field)
            cp = ftl_patterns(zh).get(field)
            if ep is not None and resolve_ftl_text(locales, "en-US", ep, {(key, field)}) != english:
                reject(entity_id, [field], "Existing English FTL has a different or dynamic value")
                continue
            if existing_zh and cp is not None and resolve_ftl_text(locales, "zh-CN", cp, {(key, field)}) != english:
                reject(entity_id, [field], "Existing Chinese FTL has a different or dynamic value")
                continue
            if ep is None:
                set_ftl_field(en, field, english)
            set_ftl_field(zh, field, chinese)
            accepted[field] = (english, chinese, source)
        if accepted:
            # A new entity message suppresses the generated lore-name override.
            # Preserve its previously displayed, untranslated fields when the
            # runtime value differs from the prototype's underlying text.
            if not existing_en and not existing_zh:
                for field, (display, raw) in {"name": ("Name", "SetName"), ".desc": ("Description", "SetDesc"),
                                              ".suffix": ("EditorSuffix", "SetSuffix")}.items():
                    value = runtime[entity_id].get(display)
                    original = runtime[entity_id].get(raw)
                    if field in accepted or not value or original is None or value == original or HAN.search(value):
                        continue
                    set_ftl_field(en, field, value)
                    set_ftl_field(zh, field, value)
                    preserved[entity_id].append({"entity": entity_id, "field": field, "preserved_text": value,
                                                 "prototype": path})
            move_from = existing_en[0] if existing_en and not existing_zh else None
            plans[entity_id] = (key, path, targets, en, zh, accepted, move_from)

    virtual_paths = defaultdict(set)
    for _, path, targets, _, _, _, _ in plans.values():
        virtual_paths[targets["zh-CN"].split("/Locale/", 1)[1].casefold()].add(path)
    collisions = {path for locations in virtual_paths.values() if len(locations) > 1 for path in locations}
    for entity_id, plan in list(plans.items()):
        if plan[1] in collisions:
            reject(entity_id, plan[5], "Multiple prototype files would use the same virtual locale path")
            del plans[entity_id]

    # A copied English-only message may contain references to keys not present
    # in Chinese. Keep those source messages intact if their dependencies cannot
    # be satisfied without introducing additional translations.
    while True:
        available = {key: set(ftl_patterns(entries[0][1])) for key, entries in locales["zh-CN"].items()
                     if len(entries) == 1}
        available.update({plan[0]: set(ftl_patterns(plan[4])) for plan in plans.values()})
        blocked = {}
        for entity_id, (key, _, _, _, zh, accepted, _) in plans.items():
            missing = [(ref, field) for ref, field in ftl_references(zh) if field not in available.get(ref, set())]
            if missing:
                blocked[entity_id] = "Missing Chinese Fluent dependencies: " + str(missing)
        if not blocked:
            break
        for entity_id, reason in blocked.items():
            reject(entity_id, plans[entity_id][5], reason)
            del plans[entity_id]

    # Group both languages by their prototype file, so they are validated and
    # written together. No entity YAML fields are changed by this operation.
    updates = defaultdict(dict)
    moves = defaultdict(dict)
    destination_entities = defaultdict(list)
    for entity_id, (key, path, targets, en, zh, accepted, move_from) in plans.items():
        updates[targets["en-US"]][key] = en
        updates[targets["zh-CN"]][key] = zh
        destination_entities[path].append(entity_id)
        if move_from is not None:
            moves[move_from[0]][key] = move_from[1]

    output = {}
    for path, entries in updates.items():
        before = sources.get(path, "")
        after = update_ftl_messages(path, before, entries)
        if after != before:
            output[path] = after
    for path, entity_ids in destination_entities.items():
        targets = plans[entity_ids[0]][2]
        en_path, zh_path = targets["en-US"], targets["zh-CN"]
        en = fluent_messages(output.get(en_path, sources.get(en_path, "")), en_path)
        zh = fluent_messages(output.get(zh_path, sources.get(zh_path, "")), zh_path)
        if message_schema(en) != message_schema(zh):
            raise ValueError(f"Reused translations would create different FTL keys for {path}")

    obsolete = []
    for path, removed in moves.items():
        if path in updates:
            raise ValueError(f"Reused translation would collide with the source FTL file: {path}")
        before = sources[path]
        after = before
        for message in sorted(removed.values(), key=lambda item: item.span.start, reverse=True):
            after = after[:message.span.start] + after[message.span.end:]
        after = trim_removed_message_gap(before, after)
        original = [item for item in FluentParser().parse(before).body
                    if not isinstance(item, ast.Message) or item.id.name not in removed]
        remaining = FluentParser().parse(after).body
        if len(original) != len(remaining) or any(not a.equals(b) for a, b in zip(original, remaining)):
            raise ValueError(f"Unrelated source FTL content would change in {path}")
        if after.strip():
            output[path] = after
        else:
            obsolete.append(path)

    applied_fields = [{"entity": entity_id, "key": key, "prototype": path, "field": field,
                       "english": english, "translation": translation, "source": source}
                      for entity_id, (key, path, _, _, _, accepted, _) in plans.items()
                      for field, (english, translation, source) in accepted.items()]
    report = {"candidate_entities": len(candidates), "candidate_fields": sum(map(len, candidates.values())),
              "applied_entities": len(plans), "applied_fields_count": len(applied_fields),
              "rejected_fields_count": len(rejected), "conflicting_fields_count": len(conflicts),
              "applied_fields": applied_fields, "rejected_fields": rejected, "conflicts": conflicts,
              "preserved_unmatched_fields": [field for entity_id in plans for field in preserved.get(entity_id, [])],
              "files": sorted(output), "removed_source_files": obsolete}
    if apply:
        write_changes(output, obsolete)
    if report_file:
        report_file.parent.mkdir(parents=True, exist_ok=True)
        report_file.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({key: value for key, value in report.items() if isinstance(value, int)}, indent=2))
    print(f"{'Applied' if apply else 'Validated'} {len(output)} locale files. No YAML prototypes were changed.")


def replace_scalar(source, node, replacement):
    start, end = node.start_mark.index, node.end_mark.index
    # libyaml excludes the UTF-8 BOM from mark indices, but the source retains it.
    if LOADER is getattr(yaml, "CSafeLoader", None) and source.startswith("\ufeff"):
        start += 1
        end += 1
    old = source[start:end]
    # A block scalar can include the indentation before the next YAML key in
    # its end mark. Keep that line break and indentation outside the new value.
    trailing = re.search(r"(?:\r?\n[ \t]*)+$", old)
    value = json.dumps(replacement, ensure_ascii=False)
    return start, end, value + (trailing.group() if trailing else "")


def validate_yaml(before, after, edits):
    previous, updated = entity_nodes(before), entity_nodes(after)
    if previous.keys() != updated.keys():
        raise ValueError("Prototype IDs changed")
    for entity_id, changes in edits.items():
        for key, value in changes.items():
            if updated[entity_id][key].value != value:
                raise ValueError(f"Incorrect replacement for {entity_id}.{key}")
    # Restore the original scalar values in the parsed node tree and compare the
    # entire YAML structure. This also catches accidental component/ID edits.
    def structure(node):
        if isinstance(node, ScalarNode):
            return node.tag, node.value
        if isinstance(node, MappingNode):
            return node.tag, tuple((structure(k), structure(v)) for k, v in node.value)
        return node.tag, tuple(structure(child) for child in node.value)
    old_tree = list(yaml.compose_all(before, Loader=LOADER))
    new_tree = list(yaml.compose_all(after, Loader=LOADER))
    def normalize(documents):
        for document in documents:
            if not isinstance(document, SequenceNode):
                continue
            for item in document.value:
                if not isinstance(item, MappingNode):
                    continue
                fields = {k.value: v for k, v in item.value if isinstance(k, ScalarNode)}
                if (isinstance(fields.get("type"), ScalarNode) and fields["type"].value == "entity"
                        and isinstance(fields.get("id"), ScalarNode)):
                    entity_id = fields["id"].value
                    for key in edits.get(entity_id, {}):
                        fields[key].value = previous[entity_id][key].value
        return tuple(structure(document) for document in documents)
    if normalize(old_tree) != normalize(new_tree):
        raise ValueError("Non-localization YAML content changed")


def plan_prototype(path, entities, messages):
    before = (ROOT / path).read_bytes().decode("utf-8")
    nodes = entity_nodes(before)
    replacements = [replace_scalar(before, nodes[entity_id][key], value)
                    for entity_id, fields in entities.items() for key, value in fields.items()]
    after = before
    for start, end, value in sorted(replacements, reverse=True):
        after = after[:start] + value + after[end:]
    validate_yaml(before, after, entities)
    return {path: after, **paired_locale_output({path: messages})}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--base", default=BASE, help="Git revision containing the English prototypes")
    parser.add_argument("--percent", type=float, default=1.0, help="Percentage of remaining Chinese YAML entities to migrate (0 audits only)")
    parser.add_argument("--percent-of-total", action="store_true", help="Calculate the percentage from the remaining and already migrated entities combined")
    parser.add_argument("--apply", action="store_true", help="Write the verified changes (default is dry-run)")
    parser.add_argument("--report", type=Path, help="Write a JSON summary to this path")
    parser.add_argument("--retain-report", type=Path, help="Keep every unresolved entity from a prior report out of this migration")
    parser.add_argument("--reorganize-existing", action="store_true", help="Reorganize the old pilot only; migrate no new entities")
    parser.add_argument("--migrate-existing-ftl", action="store_true", help="Migrate Chinese entity messages already in en-US")
    parser.add_argument("--reuse-translations", action="store_true", help="Reuse unique exact English translations from a runtime audit")
    parser.add_argument("--audit-csv", type=Path, help="Runtime missing-Chinese entity audit CSV")
    parser.add_argument("--runtime-json", type=Path, help="Runtime entity text export used for the audit")
    args = parser.parse_args()
    if args.reorganize_existing:
        reorganize_existing(args.apply)
        return
    if args.migrate_existing_ftl:
        migrate_existing_ftl(args.apply, args.report)
        return
    if args.reuse_translations:
        if args.audit_csv is None or args.runtime_json is None:
            parser.error("--reuse-translations requires --audit-csv and --runtime-json")
        reuse_translations(args.apply, args.audit_csv, args.runtime_json, args.report)
        return
    if not 0 <= args.percent <= 100:
        parser.error("--percent must be in [0, 100]")
    retained = {}
    if args.retain_report:
        retained = json.loads(args.retain_report.read_text(encoding="utf-8"))["unresolved"]

    paths = tracked_files()
    existing = set()
    migrated = set()
    for root in RESOURCE_ROOTS:
        for file in (ROOT / root / "Locale/en-US").rglob("*.ftl"):
            existing.update(MESSAGE.findall(file.read_text(encoding="utf-8")))
        for file in (ROOT / root / "Locale/zh-CN").rglob("*.ftl"):
            ids = MESSAGE.findall(file.read_text(encoding="utf-8"))
            existing.update(ids)
            relative = file.relative_to(ROOT / root / "Locale/zh-CN")
            if (file.name == f"migrated-entities-{RESOURCE_NAMES[root]}.ftl" or
                    relative.parts[0] == "prototypes" and (ROOT / root / "Locale/en-US" / relative).exists()):
                migrated.update(ids)

    candidates = defaultdict(list)
    occurrences = defaultdict(list)
    parse_errors = {}
    for path in paths:
        if "/Prototypes/" not in path or not path.endswith(".yml"):
            continue
        source = (ROOT / path).read_bytes().decode("utf-8")
        try:
            entities = entity_nodes(source)
        except yaml.YAMLError as exc:
            parse_errors[path] = str(exc)
            continue
        for entity_id, fields in entities.items():
            if fields is None:
                occurrences[entity_id].extend([path, path])
            else:
                occurrences[entity_id].append(path)
            if fields and translated_fields(fields):
                candidates[entity_id].append((path, fields))

    if retained.keys() - candidates.keys():
        raise ValueError(f"Previously unresolved entities are missing from the current Chinese prototypes: "
                         f"{sorted(retained.keys() - candidates.keys())}")

    missing = {}
    eligible = {}
    pair_conflicts = {}
    virtual_paths = defaultdict(set)
    for values in candidates.values():
        for path, _ in values:
            relative = locale_path(path, "en-US").split("/Locale/", 1)[1].casefold()
            virtual_paths[relative].add(path)
    for locations in virtual_paths.values():
        if len(locations) > 1:
            for path in locations:
                pair_conflicts[path] = "Multiple prototype files would map to the same virtual locale path"
    history = HistoricalFiles(args.base)
    historical = {}
    try:
        for entity_id, locations in candidates.items():
            if entity_id in retained:
                item = retained[entity_id]
                missing[entity_id] = item["reason"] if isinstance(item, dict) else item
                continue
            if len(occurrences[entity_id]) != 1:
                missing[entity_id] = "Duplicate entity ID in current prototypes"
                continue
            path, fields = locations[0]
            if "localizationId" in fields or f"ent-{entity_id}" in existing:
                missing[entity_id] = "Existing or custom localization message requires merging"
                continue
            if not re.fullmatch(r"[A-Za-z0-9_-]+", entity_id):
                missing[entity_id] = "Entity ID cannot be used directly as a Fluent identifier"
                continue
            if path not in pair_conflicts:
                try:
                    existing_locale_pair(path)
                    pair_conflicts[path] = None
                except (OSError, ValueError) as exc:
                    pair_conflicts[path] = str(exc)
            if pair_conflicts[path] is not None:
                missing[entity_id] = pair_conflicts[path]
                continue
            if path not in historical:
                old = history.read(path)
                try:
                    historical[path] = entity_nodes(old) if old is not None else {}
                except yaml.YAMLError:
                    historical[path] = {}
            old_fields = historical[path].get(entity_id)
            translated = translated_fields(fields)
            if not old_fields or any(
                not isinstance(old_fields.get(key), ScalarNode) or HAN.search(old_fields[key].value)
                or old_fields[key].tag != "tag:yaml.org,2002:str"
                for key in translated
            ):
                missing[entity_id] = "No matching English text for every translated field in historical file"
                continue
            eligible[entity_id] = (path, translated, {key: old_fields[key].value for key in translated})
    finally:
        history.close()

    denominator = len(candidates) + len(migrated) if args.percent_of_total else len(candidates)
    target = math.ceil(denominator * args.percent / 100)
    while True:
        selected = sorted(eligible, key=lambda entity_id: (
            entity_id not in PILOT_FIRST, hashlib.sha256(entity_id.encode()).hexdigest()
        ))[:target]
        changes = defaultdict(dict)
        messages = defaultdict(lambda: {"en-US": [], "zh-CN": []})
        for entity_id in selected:
            path, translated, english = eligible[entity_id]
            changes[path][entity_id] = english
            messages[path]["en-US"].append(make_message(entity_id, english))
            messages[path]["zh-CN"].append(make_message(entity_id, {key: node.value for key, node in translated.items()}))

        output = {}
        failed = {}
        for path, entities in changes.items():
            try:
                output.update(plan_prototype(path, entities, messages[path]))
            except (ValueError, OSError, yaml.YAMLError) as exc:
                failed[path] = f"Validation failed in {path}: {exc}"
        if not failed:
            break
        for entity_id, (path, _, _) in list(eligible.items()):
            if path in failed:
                missing[entity_id] = failed[path]
                del eligible[entity_id]

    report = {
        "base": args.base, "percent": args.percent, "percentage_denominator": denominator,
        "target_entities": target, "candidate_entities": len(candidates),
        "already_migrated_entities": len(migrated),
        "retained_entities": len(retained),
        "eligible_entities": len(eligible), "selected_entities": len(selected),
        "selected_fields": sum(len(eligible[entity_id][1]) for entity_id in selected),
        "selected": selected, "files": sorted(output),
        "unresolved": {entity_id: {"reason": reason, "paths": occurrences[entity_id]}
                       for entity_id, reason in sorted(missing.items())},
        "unparsed_prototype_files": parse_errors,
    }
    if args.apply:
        write_changes(output)
    if args.report:
        args.report.parent.mkdir(parents=True, exist_ok=True)
        args.report.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({key: value for key, value in report.items() if key not in {"selected", "files", "unresolved", "unparsed_prototype_files"}}, indent=2))
    print(f"{'Applied' if args.apply else 'Validated'} {len(output)} files; {len(missing)} entities need manual review.")


if __name__ == "__main__":
    main()
