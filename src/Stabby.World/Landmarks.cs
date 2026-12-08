using System;

namespace Stabby.World
{
    public sealed class Landmark
    {
        public readonly int Id, Shape;
        public readonly string Name, Stream;
        public readonly bool BesideRoad, LakeRim;

        public Landmark(int id, string name, string stream, int shape, bool besideRoad = false, bool lakeRim = false)
        {
            Id = id; Name = name; Stream = stream; Shape = shape; BesideRoad = besideRoad; LakeRim = lakeRim;
        }
    }

    public static class Landmarks
    {
        public static readonly Landmark[] All =
        {
            new Landmark(0, "", "", -1),
            new Landmark(ObjectField.Hilltop, "hilltop", "discoveries", ObjectPart.StoneRing),
            new Landmark(ObjectField.Clearing, "clearing", "discoveries-clearing", -1),
            new Landmark(ObjectField.Camp, "camp", "discoveries-camp", ObjectPart.Campsite),
            new Landmark(ObjectField.Hermit, "hermit", "discoveries-hermit", ObjectPart.Hermitage),
            new Landmark(ObjectField.Shrine, "shrine", "discoveries-shrine", ObjectPart.Wayside, besideRoad: true),
            new Landmark(ObjectField.Ruin, "ruin", "discoveries-ruin", ObjectPart.Ruin),
            new Landmark(ObjectField.Spring, "spring", "discoveries-spring", ObjectPart.HotSpring),
            new Landmark(ObjectField.FairyRing, "fairy-ring", "discoveries-fairy-ring", ObjectPart.FairyRing),
            new Landmark(ObjectField.Geyser, "geyser", "discoveries-geyser", ObjectPart.Geyser),
            new Landmark(ObjectField.MudPot, "mud-pot", "discoveries-mud-pot", ObjectPart.MudPot),
            new Landmark(ObjectField.WolfDen, "wolf-den", "discoveries-wolf-den", ObjectPart.WolfDen),
            new Landmark(ObjectField.Dungeon, "dungeon", "discoveries-dungeon", ObjectPart.Dungeon),
            new Landmark(ObjectField.Overlook, "overlook", "discoveries-overlook", ObjectPart.Overlook),
            new Landmark(ObjectField.Bones, "bones", "discoveries-bones", ObjectPart.Bones),
            new Landmark(ObjectField.SaltTower, "salt-tower", "discoveries-salt-tower", ObjectPart.SaltTower),
            new Landmark(ObjectField.FallenTree, "fallen-tree", "discoveries-fallen-tree", ObjectPart.FallenTree),
            new Landmark(ObjectField.LoneInn, "lone-inn", "discoveries-lone-inn", ObjectPart.Inn),
            new Landmark(ObjectField.Monument, "monument", "discoveries-monument", ObjectPart.Monument),
            new Landmark(ObjectField.Shipwreck, "shipwreck", "discoveries-shipwreck", ObjectPart.Shipwreck),
            new Landmark(ObjectField.Watchtower, "watchtower", "discoveries-watchtower", ObjectPart.Watchtower),
            new Landmark(ObjectField.SunkenTemple, "sunken-temple", "discoveries-sunken-temple", ObjectPart.SunkenTemple, lakeRim: true),
            new Landmark(ObjectField.AncientTree, "ancient-tree", "discoveries-ancient-tree", ObjectPart.AncientTree),
            new Landmark(ObjectField.FumaroleField, "fumarole-field", "discoveries-fumarole-field", ObjectPart.FumaroleField),
            new Landmark(ObjectField.GreatMushroom, "great-mushroom", "discoveries-great-mushroom", ObjectPart.GreatMushroom),
            new Landmark(ObjectField.Lodestone, "lodestone", "discoveries-lodestone", ObjectPart.Lodestone),
            new Landmark(ObjectField.PetrifiedForest, "petrified-forest", "discoveries-petrified-forest", ObjectPart.PetrifiedForest),
            new Landmark(ObjectField.BurntCamp, "burnt-camp", "discoveries-burnt-camp", ObjectPart.BurntCamp),
            new Landmark(ObjectField.LostCamp, "lost-camp", "discoveries-lost-camp", ObjectPart.LostCamp),
            new Landmark(ObjectField.RangerHut, "ranger-hut", "discoveries-ranger-hut", ObjectPart.RangerHut),
            new Landmark(ObjectField.SummitCairn, "summit-cairn", "discoveries-summit-cairn", ObjectPart.SummitCairn),
            new Landmark(ObjectField.CastawayWreck, "castaway-wreck", "discoveries-castaway-wreck", ObjectPart.CastawayWreck),
        };

        public static int IdOf(string name) => Array.FindIndex(All, l => l.Name == name);
    }
}
