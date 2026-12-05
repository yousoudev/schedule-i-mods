"""Prepare a disposable copy of a 0.4.7f12 save for GameProbe; never modify the source."""
import json
from pathlib import Path
import shutil
import sys

source = Path(sys.argv[1]).resolve()
dest = Path(sys.argv[2]).resolve()
if dest.exists() or source in dest.parents or dest in source.parents:
    raise SystemExit("Choose a new fixture folder outside the source save.")
shutil.copytree(source, dest)
version = "0.4.7f12"

def item(kind="ItemData", product="", quantity=0, packaging=""):
    data = dict(DataType=kind, DataVersion=0, GameVersion=version, ID=product, Quantity=quantity)
    if product:
        data.update(Quality="Standard", PackagingID=packaging)
    return json.dumps(data)

def weed(product, count, pack="baggie"):
    return item("WeedData", product, count, pack)

layout = {
    "benji_coleman": ([weed("ogkush", 3), weed("ogkush", 2, "jar")], [weed("ogkush", 1, "brick")]),
    "brad_crosby": ([], []),
    "jane_lucero": ([weed("ogkush", 10), weed("sourdiesel", 3, "jar"), weed("greencrack", 15),
                     weed("granddaddypurple", 1, "brick")], []),
    "molly_presley": ([item("ShroomData", "shroom", 1, "baggie")], []),
    "leo_rivers": ([weed("greencrack", 50, "brick"), item("CocaineData", "cocaine", 4, "brick"),
                    item("CocaineData", "cocaine", 19, "baggie"), item("MethData", "meth", 6, "brick"),
                    item("MethData", "meth", 4, "baggie")], []),
    "wei_long": ([], []),
}
p = dest / "NPCs.json"
data = json.loads(p.read_text(encoding="utf-8-sig"))
found = set()
for npc in data["NPCs"]:
    base = json.loads(npc["BaseData"])
    name = base["ID"]
    if name not in layout:
        continue
    regular, extra = layout[name]
    found.add(name)
    base.update(Recruited=name != "wei_long", AssignedCustomerIDs=[], ActiveContractGUIDs=[])
    values = base["OverflowItems"]["Items"]
    values[:] = extra + [item()] * (len(values) - len(extra))
    npc["BaseData"] = json.dumps(base)
    if name == "wei_long":
        for extra_data in npc["AdditionalDatas"]:
            if extra_data["Name"] == "Relationship":
                relation = json.loads(extra_data["Contents"])
                relation.update(Unlocked=False, RelationDelta=0, UnlockType=0)
                extra_data["Contents"] = json.dumps(relation)
    inv = next((x for x in npc["AdditionalDatas"] if x["Name"] == "Inventory"), None)
    if inv is None:
        inv = {"Name": "Inventory"}
        npc["AdditionalDatas"].append(inv)
    inv["Contents"] = json.dumps({"Items": regular + [item()] * (5 - len(regular))})
if found != layout.keys():
    raise SystemExit("This fixture requires a save containing the six playable dealers.")
p.write_text(json.dumps(data), encoding="utf-8")
Path(str(dest) + ".disposable").touch()
