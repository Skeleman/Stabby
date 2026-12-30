#!/usr/bin/env python3
# usage: style-trial.py adobe|temperate|alpine|stilt   gives steppe towns that building style and its street paving, with a trial generator version
import pathlib, re, sys

root = pathlib.Path(__file__).resolve().parents[2]
trial = {
    "adobe": (610, "sandstone-slabs", "sandstone-slabs"),
    "temperate": (9001, "town-lane", "town-square"),
    "alpine": (9002, "split-stone", "split-stone"),
    "stilt": (9003, "plank-walk", "plank-walk"),
}
style = sys.argv[1]
version, lane, square = trial[style]


def edit(path, change):
    file = root / path
    text = file.read_bytes().decode("utf-8")
    file.write_bytes(change(text).encode("utf-8"))


def objects(text):
    text = re.sub(r'("family": "\w+", "biomes": \[)"steppe"(?:, )?', r"\1", text)
    if style != "temperate":
        text, n = re.subn(r'("id": "%s"[^\n]*"biomes": \[)' % style, r'\1"steppe", ', text)
        assert n == 1
    text, n = re.subn(r'"lane": "[\w-]+", "square": "[\w-]+"', f'"lane": "{lane}", "square": "{square}"', text)
    assert n == 1
    return text


edit("content/objects.json", objects)
edit("src/Stabby.World/WorldConfig.cs", lambda t: re.sub(r"(GeneratorVersion = )\d+", r"\g<1>%d" % version, t))
print(f"steppe towns: {style}, lanes {lane}, squares {square}, generator {version}")
