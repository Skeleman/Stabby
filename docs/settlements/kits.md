# House kits

Each architectural style carries a kit: a few options per slot (plan, roof
form, roofing, pitch, door placement, window count, corner posts, door
lantern). The lists live beside the other style data in
`src/Stabby.World/BuildingStyles.cs` (`StyleKits`), because builders are keyed
on the mesh key alone and read no content.

From each kit's valid combinations (earth roofing only on flat roofs, the
detailed straw roof only with gables), twelve are chosen once, spread as far
apart as possible. Those twelve are that style's house variants.

`Structures.ChooseHouse` picks a house's combination from its building hash,
cycles through all twelve before repeating, and avoids the combination of its
nearest already-placed neighbours, preferring the one that shares the fewest
slots with the two nearest. A town takes one style, so every house in it
belongs to the same family.
