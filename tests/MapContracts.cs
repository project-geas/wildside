// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Wol.Games.Wild3;

namespace Wol.Games.Wild3.Tests;

/// <summary>
/// Checks the map of the installed disc: the slices the retail executable names, the blocks a slice holds, the
/// descriptors that describe a stage, the cells a stage is made of and the objects it places. Argument:
/// <c>--install-root=DIR</c>.
/// </summary>
public partial class MapContracts : Node
{
    public override void _Ready()
    {
        try
        {
            string root = "";
            foreach (string argument in OS.GetCmdlineUserArgs())
                if (argument.StartsWith("--install-root=", StringComparison.Ordinal)) root = argument["--install-root=".Length..];
            if (root.Length == 0) throw new InvalidOperationException("pass --install-root=");

            byte[] executableBytes = File.ReadAllBytes(Path.Combine(root, "disc", Wild3Executable.File));
            var executable = new Wild3Executable(executableBytes);
            var map = new Wild3Map(Path.Combine(root, "disc", Wild3Map.File), executable);

            // a new game's Drifters start at their own levels with that level's maximum HP from the executable's table:
            // the longplay's Virginia 31, Jet 71, Clive 153 and Gallows 117
            if (!executable.DrifterArmLoads.SequenceEqual([5, 4, 2, 3]))
                throw new InvalidOperationException($"The Drifters' ARMs load [{string.Join(",", executable.DrifterArmLoads)}], not the longplay's 5, 4, 2 and 3.");
            if (!executable.DrifterStartLevels.SequenceEqual([1, 3, 5, 3]))
                throw new InvalidOperationException($"The Drifters start at levels [{string.Join(",", executable.DrifterStartLevels)}], not 1, 3, 5 and 3.");
            {
                var startWorld = new Wild3World(64) { ExperienceTable = executable.ExperienceTable, DrifterStatsByLevel = executable.DrifterStatsByLevel, DrifterArms = executable.DrifterArms, DrifterStartLevels = executable.DrifterStartLevels };
                int[] opening = [31, 71, 153, 117];
                for (int drifter = 0; drifter < 4; drifter++)
                    if (startWorld.NewDrifter("d", drifter) is var made && (made.MaxHp != opening[drifter] || made.Level != executable.DrifterStartLevels[drifter]))
                        throw new InvalidOperationException($"Drifter {drifter} starts at level {made.Level} with {made.MaxHp} HP, not the longplay's {opening[drifter]}.");
                Wild3PartyMember virginia = startWorld.NewDrifter("Virginia", 0);
                if (virginia.Attack != 20 || virginia.Defense != 12 || virginia.Magic != 18 || virginia.MagicDefense != 16 || virginia.Aim != 34 || virginia.Eva != 27 || virginia.Rfx != 29)
                    throw new InvalidOperationException($"Virginia's level 1 statistics are ATT {virginia.Attack} DEF {virginia.Defense} MAG {virginia.Magic} MGR {virginia.MagicDefense} AIM {virginia.Aim} EVA {virginia.Eva} RFX {virginia.Rfx}, not the executable's 12 + 8, 12, 18, 16, 18 + 16, 27 and 29.");
                virginia.ApplyLevelUp(startWorld.StatsFor(virginia));
                if (virginia.MaxHp != 42 || virginia.Attack != 14 + 8 || virginia.Rfx != 35)
                    throw new InvalidOperationException("Virginia's level 2 statistics should be the executable's (42 HP, ATT 14 + 8, RFX 35).");
                if (executable.BattleCameras[0] != (-225, -170, -534, 0, 0, 0) || executable.FormationCamera(18) != 0)
                    throw new InvalidOperationException($"The executable's battle camera 0 reads {executable.BattleCameras[0]}, and formation 18 names {executable.FormationCamera(18)}, not (-225, -170, -534) at the middle and 0.");
            }

            // Gob's Hideout's room 8 draws its random battles from formations 175 to 180 (block 4's group 0), one to three
            // Gobs (98) each, as the longplay's battles there show
            if (map.Slices.Count > 8 && map.EncounterFormations(map.Slices[8]) is var hideout
                && (!hideout.SequenceEqual([175, 176, 177, 178, 179, 180])
                    || hideout.Any(formation => executable.FormationMonsters(formation) is not { Count: >= 1 and <= 3 } gobs || gobs.Any(monster => monster != 98))))
                throw new InvalidOperationException($"Room 8's encounter table names [{string.Join(",", hideout)}], not formations 175 to 180 of Gobs.");

            // and opens them by the weights 95, 0, 5, 0 that lead the same group
            if (map.Slices.Count > 8 && map.EncounterOpenings(map.Slices[8]) is var openings && openings != new Wild3EncounterOpenings(95, 0, 5, 0))
                throw new InvalidOperationException($"Room 8's opening weights read {openings}, not 95, 0, 5, 0.");

            // and fills its encounter gauge to 400 with odds of 100 (block 4's settings 1 and 2)
            if (map.Slices.Count > 8 && map.EncounterRate(map.Slices[8]) is var rate && rate != (400, 100))
                throw new InvalidOperationException($"Room 8's encounter rate reads {rate}, not a gauge of 400 with odds of 100.");

            Wild3MapSlice alternateLayout = map.Slices[204];
            if (map.EncounterArea(alternateLayout) != -1 || map.EncounterRate(alternateLayout) is not null
                || map.EncounterOpenings(alternateLayout) is not null || map.EncounterFormations(alternateLayout).Count != 0)
                throw new InvalidOperationException("Slice 204's alternate block layout was read as a regular field encounter table.");

            // room 8's last texture block runs on to the slice's end; it still holds the Gobs' 256 by 256 picture (texture 12)
            if (map.Slices.Count > 8 && !map.DecodeStageTexturesByIndex(8).Any(texture => texture.Index == 12 && texture.Width == 256 && texture.Height == 256))
                throw new InvalidOperationException("Room 8 decodes no 256 by 256 texture 12, the Gobs' picture.");

            // The executable's own table of the map's slices: nine hundred and sixty-two sector numbers that rise.
            if (executable.MapSlices.Count != Wild3Executable.MapSliceCount)
                throw new InvalidOperationException($"The executable names {executable.MapSlices.Count} map slices, not {Wild3Executable.MapSliceCount}.");
            if (executable.MapSlices[0] != 0) throw new InvalidOperationException("The first map slice does not begin at the start of the map file.");
            if (executable.MapSlices[Wild3Executable.MapSliceCount - 1] != 0x31DEF000)
                throw new InvalidOperationException($"The last map slice begins at {executable.MapSlices[Wild3Executable.MapSliceCount - 1]:X8}, not 31DEF000.");
            for (int index = 1; index < executable.MapSlices.Count; index++)
                if (executable.MapSlices[index] <= executable.MapSlices[index - 1])
                    throw new InvalidOperationException("The executable's table of the map's slices does not rise.");

            // The map file itself.
            if (map.Length != 836696064) throw new InvalidOperationException($"The map file is {map.Length} bytes long, not 836696064.");
            if (map.Slices.Count != Wild3Executable.MapSliceCount)
                throw new InvalidOperationException($"The map file is cut into {map.Slices.Count} slices, not {Wild3Executable.MapSliceCount}.");

            // A slice's blocks: a table of addresses, then the blocks tiling the slice from its own offset 0x200.
            Wild3MapSlice world = map.Slices[0];
            if (world.Blocks.Count != 71) throw new InvalidOperationException($"The first slice holds {world.Blocks.Count} blocks, not 71.");
            if (world.Blocks[0] != Wild3Map.Base + 0x200)
                throw new InvalidOperationException("The first slice's first block does not begin at the slice's own offset 0x200.");
            for (int index = 1; index < world.Blocks.Count; index++)
                if (world.Blocks[index] <= world.Blocks[index - 1])
                    throw new InvalidOperationException("A slice's blocks do not rise.");

            // The stage descriptors: every slice holds two tagged "213" and two tagged "216".
            IReadOnlyList<Wild3StageDescriptor> descriptors = map.Descriptors(world);
            if (descriptors.Count != 4) throw new InvalidOperationException($"The first slice holds {descriptors.Count} stage descriptors, not 4.");
            if (descriptors.Count(descriptor => descriptor.Tag == "213") != 2 || descriptors.Count(descriptor => descriptor.Tag == "216") != 2)
                throw new InvalidOperationException("The first slice does not hold two '213' and two '216' descriptors.");
            foreach (Wild3StageDescriptor descriptor in descriptors)
            {
                // The '213' descriptor names the stage's own records; the '216' one is the stage's header.
                int named = descriptor.Tag == "213" ? 13 : 0;
                if (descriptor.Pointers.Count != named)
                    throw new InvalidOperationException($"The {descriptor.Tag} descriptor names {descriptor.Pointers.Count} records, not {named}.");
                foreach (uint pointer in descriptor.Pointers)
                    if (pointer < Wild3Map.Base || pointer - Wild3Map.Base >= (uint)map.Length)
                        throw new InvalidOperationException("A stage descriptor names a record outside the map image.");
            }
            // The descriptor block carries the animation magic behind its tag.
            bool magic = false;
            for (int index = 0; index < world.Blocks.Count && !magic; index++)
            {
                byte[] block = map.Block(world, index);
                if (block.Length < 12) continue;
                if (block[3] != 0 || block[0] != (byte)'2' || block[1] != (byte)'1') continue;
                magic = block[8] == 0x0A && block[9] == 0x41 && block[10] == 0x4E && block[11] == 0x4D;
            }
            if (!magic) throw new InvalidOperationException("No stage descriptor of the first slice carries the animation magic.");

            // The world map's cells: three hundred and seventy-two of them.
            IReadOnlyList<Wild3MapCell> cells = map.Cells(world);
            if (cells.Count != 372) throw new InvalidOperationException($"The world map holds {cells.Count} cells, not 372.");
            Wild3MapCell first = cells[0];
            if (first.Flags != 0x20100001) throw new InvalidOperationException($"The world map's first cell carries the flags {first.Flags:X8}, not 20100001.");
            if (!first.Stands) throw new InvalidOperationException("The world map's first cell does not stand on the stage's ground.");
            // The disc writes the first cell's x as the denormal 0x00010000, which is a number so small it is zero.
            if (Math.Abs(first.X) > 1e-3f || first.Y != 0 || first.Z != 128)
                throw new InvalidOperationException("The world map's first cell is not where the disc puts it.");
            if (first.Entries.Count != 1) throw new InvalidOperationException("The world map's first cell does not hold one entry.");
            Wild3MapVertex entry = first.Numbers[0];
            if (entry.W != 1) throw new InvalidOperationException("The world map's first cell's entry does not end with the disc's own one.");
            float length = (float)Math.Sqrt(entry.X * entry.X + entry.Y * entry.Y + entry.Z * entry.Z);
            if (Math.Abs(length - 1) > 0.001f)
                throw new InvalidOperationException($"The world map's first cell's entry is not a unit length ({length}).");

            // The world map's own numbers: the field's scale, its length, its offset, its height, and the count of
            // its cells.
            Wild3MapNumbers values = map.Values(world);
            if (values.Words.Count < 8) throw new InvalidOperationException($"The world map's numbers hold {values.Words.Count} values, not the disc's.");
            float[] expected = [-0.5f, 32500f, -1100f, 20f, 0f, 12000f, 0f];
            for (int index = 0; index < expected.Length; index++)
                if (values.Float(index) != expected[index])
                    throw new InvalidOperationException($"The world map's number {index} is {values.Float(index)}, not {expected[index]}.");
            // The eighth word is a whole number where the words before it are floats.
            if (values.Words[7] != 372)
                throw new InvalidOperationException($"The world map's eighth number is the word {values.Words[7]}, not 372.");
            if (values.CellCount != cells.Count)
                throw new InvalidOperationException($"The world map's own count of its cells is {values.CellCount}, not {cells.Count}.");

            // A stage's cells: the places the stage puts its objects, and the ground they stand on.
            Wild3MapSlice stage = map.Slices[12];
            IReadOnlyList<Wild3MapCell> stageCells = map.Cells(stage);
            if (stageCells.Count != 22) throw new InvalidOperationException($"The twelfth slice holds {stageCells.Count} cells, not 22.");
            Wild3MapCell place = stageCells.First(cell => cell.Names);
            if (place.Place.X != 280 || place.Place.Y != -140 || place.Place.Z != 35)
                throw new InvalidOperationException($"The stage's first place is not where the disc puts it ({place.Place.X}, {place.Place.Y}, {place.Place.Z}).");
            Wild3MapCell ground = stageCells.First(cell => cell.Stands && cell.Numbers.Count > 0);
            Wild3MapVertex normal = ground.Numbers[0];
            float up = (float)Math.Sqrt(normal.X * normal.X + normal.Y * normal.Y + normal.Z * normal.Z);
            if (Math.Abs(up - 1) > 0.001f)
                throw new InvalidOperationException($"The stage's ground does not carry a unit normal ({up}).");

            // The area's meshes: the stage's own props, each written in the disc's own ground format, and the
            // ground the stage stands in at the disc's own full detail.
            IReadOnlyList<Wild3StageMesh> props = map.Props(world);
            if (props.Count != 39) throw new InvalidOperationException($"The world map's area holds {props.Count} meshes, not 39.");
            int propCorners = props.Sum(prop => prop.Corners.Count);
            if (propCorners != 62860) throw new InvalidOperationException($"The world map's area holds {propCorners} corners, not 62860.");
            if (props[0].Corners.Count != 3 || props[0].TriangleCount != 1)
                throw new InvalidOperationException("The first of the world map's area's meshes is not the piece the disc writes.");
            foreach (Wild3StageMesh prop in props)
                foreach (Wild3StageMesh.Corner corner in prop.Corners)
                    if (corner.Colour.W <= 0) throw new InvalidOperationException("A corner of the world map's area is drawn with no colour of its own.");
            float far = props.SelectMany(prop => prop.Corners).Max(corner => corner.Place.X);
            if (Math.Abs(far - 32500f) > 0.01f)
                throw new InvalidOperationException($"The world map's own ground reaches {far}, not 32500.");
            IReadOnlyList<Wild3StageMesh> stageProps = map.Props(stage);
            if (stageProps.Count != 7) throw new InvalidOperationException($"The twelfth slice holds {stageProps.Count} meshes, not 7.");

            // The objects of the world map: the box each takes up and the boxes it is made of. The box an object
            // takes up is the union of the boxes it is made of: its far end in each direction is the farthest of
            // theirs and its fourth number is the largest of theirs.
            IReadOnlyList<Wild3MapObject> objects = map.Objects(world);
            if (objects.Count == 0) throw new InvalidOperationException("The world map holds no objects.");
            foreach (Wild3MapObject item in objects)
            {
                if (item.Boxes.Count == 0) throw new InvalidOperationException("An object of the world map holds no boxes.");
                if (float.IsNaN(item.Box.Fourth) || float.IsInfinity(item.Box.Fourth))
                    throw new InvalidOperationException("An object of the world map has no size.");
                if (Math.Abs(item.Box.Minimum.X - item.Boxes.Min(box => box.Minimum.X)) > 0.01f ||
                    Math.Abs(item.Box.Maximum.X - item.Boxes.Max(box => box.Maximum.X)) > 0.01f ||
                    Math.Abs(item.Box.Minimum.Y - item.Boxes.Min(box => box.Minimum.Y)) > 0.01f ||
                    Math.Abs(item.Box.Maximum.Y - item.Boxes.Max(box => box.Maximum.Y)) > 0.01f ||
                    Math.Abs(item.Box.Minimum.Z - item.Boxes.Min(box => box.Minimum.Z)) > 0.01f ||
                    Math.Abs(item.Box.Maximum.Z - item.Boxes.Max(box => box.Maximum.Z)) > 0.01f ||
                    Math.Abs(item.Box.Fourth - item.Boxes.Max(box => box.Fourth)) > 0.01f)
                    throw new InvalidOperationException("An object of the world map does not take up the union of its own boxes.");
            }
            // One object of the world map: the disc gives it a known box.
            Wild3MapObject firstObject = objects.First(item =>
                Math.Abs(item.Box.Minimum.X - (-25.45619f)) < 0.01f &&
                Math.Abs(item.Box.Maximum.X - 48.50224f) < 0.01f &&
                Math.Abs(item.Box.Minimum.Y - (-91.46317f)) < 0.01f &&
                Math.Abs(item.Box.Maximum.Y - 1.80119f) < 0.01f);
            if (firstObject.Boxes.Count != 12)
                throw new InvalidOperationException($"The world map's object holds {firstObject.Boxes.Count} boxes, not 12.");
            if (Math.Abs(firstObject.Box.Fourth - 50.32928f) > 0.01f)
                throw new InvalidOperationException($"The world map's object has the fourth number {firstObject.Box.Fourth}, not 50.32928.");

            // The map as a whole: nearly every slice carries the stage's own records, and most carry cells.
            int withCells = 0;
            for (int index = 0; index < map.Slices.Count; index++)
                if (map.Cells(map.Slices[index]).Count > 0) withCells++;
            if (withCells < 800)
                throw new InvalidOperationException($"Only {withCells} of the map's slices hold cells.");

            // The meshes the map holds: every mesh on the disc begins the same way and expands to a whole number of
            // sixteen-byte items. The world map holds one, and the area of the attract stage holds two.
            IReadOnlyList<Wild3PackedBlock> worldMeshes = map.Meshes(world);
            if (worldMeshes.Count != 39) throw new InvalidOperationException($"The world map holds {worldMeshes.Count} meshes, not 39.");
            foreach (Wild3PackedBlock mesh in worldMeshes)
            {
                if (mesh.ExpandedSize % Wild3PackedBlock.MeshItemBytes != 0)
                    throw new InvalidOperationException($"A mesh of the world map expands to {mesh.ExpandedSize} bytes, not a whole number of sixteen-byte items.");
                if (mesh.Stored.Length >= mesh.ExpandedSize)
                    throw new InvalidOperationException("A mesh of the world map is not packed smaller than it expands to.");
            }
            IReadOnlyList<Wild3PackedBlock> openingMeshes = map.Meshes(map.Slices[904]);
            if (openingMeshes.Count != 2) throw new InvalidOperationException($"The area of the stage the game starts on holds {openingMeshes.Count} meshes, not 2.");
            foreach (Wild3PackedBlock mesh in openingMeshes)
            {
                if (mesh.ExpandedSize != 336 || mesh.MeshItems != 21)
                    throw new InvalidOperationException($"A mesh of the opening area expands to {mesh.ExpandedSize} bytes, not 336.");
                if (mesh.Tag.Length != 0) throw new InvalidOperationException($"A mesh of the opening area carries the tag {mesh.Tag}.");
            }
            // Every mesh of the map expands to a whole number of sixteen-byte items. The map keeps most of its areas
            // in pools, and the pool's sections hold the meshes.
            int withMesh = 0;
            for (int index = 0; index < map.Slices.Count; index += 37)
                foreach (Wild3PackedBlock mesh in map.Meshes(map.Slices[index]))
                {
                    withMesh++;
                    if (mesh.ExpandedSize % Wild3PackedBlock.MeshItemBytes != 0)
                        throw new InvalidOperationException($"A mesh of the map expands to {mesh.ExpandedSize} bytes, not a whole number of sixteen-byte items.");
                    if (mesh.Stored.Length >= mesh.ExpandedSize)
                        throw new InvalidOperationException("A mesh of the map is not packed smaller than it expands to.");
                }
            if (withMesh < 100)
                throw new InvalidOperationException($"The map's slices hold {withMesh} meshes, not the disc's many.");

            // Boot Hill (slice 161) draws its static models in thirty sections: each material is read from its own
            // section's offset, so the house-front sheet (texture 16) dresses walls, not the ground.
            float tallestHouseFront = 0f;
            foreach (Wild3StageModel model in map.StageModels(map.Slices[161]))
                foreach (Wild3StageModelPart part in model.Parts)
                    if (part.TextureIndex == 16)
                        tallestHouseFront = Math.Max(tallestHouseFront, part.Mesh.Maximum.Y - part.Mesh.Minimum.Y);
            if (tallestHouseFront < 300f)
                throw new InvalidOperationException($"Boot Hill's house fronts stand {tallestHouseFront} high; a section's materials were read from the wrong place.");

            // Slice block 1 halfwords 9..11 (0x164DF8 Drifters) and 12..14 (0x1C45B8 NPCs/objects) carry light tints.
            int tintedSlices = 0, objectTintedSlices = 0, screenTintedSlices = 0;
            for (int index = 0; index < map.Slices.Count; index++)
            {
                (float tr, float tg, float tb) = map.CharacterLightTint(map.Slices[index]);
                if (tr < 0f || tr > 2f || tg < 0f || tg > 2f || tb < 0f || tb > 2f)
                    throw new InvalidOperationException($"Slice {index} character light tint out of range: ({tr}, {tg}, {tb}).");
                if (MathF.Abs(tr - 1f) > 0.001f || MathF.Abs(tg - 1f) > 0.001f || MathF.Abs(tb - 1f) > 0.001f)
                    tintedSlices++;
                (float or_, float og, float ob) = map.ObjectLightTint(map.Slices[index]);
                if (or_ < 0f || or_ > 2f || og < 0f || og > 2f || ob < 0f || ob > 2f)
                    throw new InvalidOperationException($"Slice {index} object light tint out of range: ({or_}, {og}, {ob}).");
                if (MathF.Abs(or_ - 1f) > 0.001f || MathF.Abs(og - 1f) > 0.001f || MathF.Abs(ob - 1f) > 0.001f)
                    objectTintedSlices++;
                (int sr, int sg, int sb) = map.ScreenTint(map.Slices[index]);
                if (sr != 0 || sg != 0 || sb != 0) screenTintedSlices++;
            }
            if (tintedSlices == 0 || objectTintedSlices == 0)
                throw new InvalidOperationException($"Expected non-neutral retail block 1 light tints: char={tintedSlices}, obj={objectTintedSlices}.");

            // Retail Town Item Shop (0x002F1FF0 / 0x298690) & Black Market (0x002F2010 / 0x298800 / 0x2989D0, 50x markup) contracts.
            if (executable.RetailItemShopIds.Count != 11 || executable.RetailItemShopIds[0] != Wild3ItemIds.Antidote || executable.RetailItemShopIds[10] != Wild3Shop.WorldScreenItemId)
                throw new InvalidOperationException($"SCUS_972.03 0x002F1FF0 expected 11 Item Shop entries ending in World Screen (#31), got {executable.RetailItemShopIds.Count}.");
            if (executable.RetailBlackMarketIds.Count != 25 || executable.RetailBlackMarketIds[0] != Wild3ItemIds.HealBerry || executable.RetailBlackMarketIds[24] != Wild3ItemIds.DragonFossil)
                throw new InvalidOperationException($"SCUS_972.03 0x002F2010 expected 25 Black Market entries, got {executable.RetailBlackMarketIds.Count}.");
            {
                var shopWorld = new Wild3World(32);
                shopWorld.Party.Add(new Wild3PartyMember("Virginia", 10, 200, 20, 10, 10));
                shopWorld.Party.Add(new Wild3PartyMember("Jet", 10, 200, 20, 10, 10));
                shopWorld.Party.Add(new Wild3PartyMember("Clive", 10, 200, 20, 10, 10));
                shopWorld.Party.Add(new Wild3PartyMember("Gallows", 10, 200, 20, 10, 10));

                // Item shop includes World Screen (5,000 G) when unowned and hides it once owned (0x2986B0).
                Wild3Shop itemShop0 = Wild3Shop.CreateRetailItemShop(executable, shopWorld);
                if (itemShop0.Stock.Count != 11 || itemShop0.Stock[10].BuyPrice != 5000)
                    throw new InvalidOperationException($"Retail Item Shop unowned World Screen mismatch: count={itemShop0.Stock.Count}, lastPrice={itemShop0.Stock[^1].BuyPrice}.");
                shopWorld.SetItemCount(Wild3Shop.WorldScreenItemId, 1);
                Wild3Shop itemShop1 = Wild3Shop.CreateRetailItemShop(executable, shopWorld);
                if (itemShop1.Stock.Count != 10)
                    throw new InvalidOperationException($"Retail Item Shop must hide World Screen (#31) once owned: got {itemShop1.Stock.Count}.");

                // Black Market base unlocks: only EX File Key (9,999,999 G), Warp Star (1,000 G), Dragon Fossil (2,000 G).
                Wild3Shop bmBase = Wild3Shop.CreateRetailBlackMarket(executable, shopWorld);
                if (bmBase.Stock.Count != 3 || bmBase.Stock[0].BuyPrice != 9_999_999 || bmBase.Stock[1].BuyPrice != 1000 || bmBase.Stock[2].BuyPrice != 2000)
                    throw new InvalidOperationException($"Retail Black Market base stock/50x price mismatch: count={bmBase.Stock.Count}.");

                // Unlock Gimel Coin (Relic Coin #25 -> 300 G), Growth Egg (party MaxMtc sum >= 50, 0x00298958 -> 50,000 G), Moonstone (flag 0x25+0xF3B -> 50,000 G), Heal Berry (garden 100 -> 1,000 G), and hide EX File Key (flag 0x79A).
                shopWorld.SetItemCount(Wild3ItemIds.RelicCoin, 1);
                shopWorld.Party[0].MaxMtc = 20; shopWorld.Party[1].MaxMtc = 10; shopWorld.Party[2].MaxMtc = 10; shopWorld.Party[3].MaxMtc = 10; // sum = 50
                Wild3Shop bmUnlocked = Wild3Shop.CreateRetailBlackMarket(
                    executable,
                    shopWorld,
                    hasGameFlag: f => f == Wild3Shop.ExFileKeyPurchasedFlag || f == Wild3ItemIds.Moonstone + Wild3Shop.BlackMarketGearFlagOffset,
                    healBerryGardenCount: 100);
                if (bmUnlocked.Stock.Count != 6)
                    throw new InvalidOperationException($"Retail Black Market unlock count mismatch: got {bmUnlocked.Stock.Count}, expected 6.");
                if (bmUnlocked.Stock[0].ItemId != Wild3ItemIds.HealBerry || bmUnlocked.Stock[0].BuyPrice != 1000 ||
                    bmUnlocked.Stock[1].ItemId != Wild3ItemIds.GimelCoin || bmUnlocked.Stock[1].BuyPrice != 300 ||
                    bmUnlocked.Stock[2].ItemId != Wild3ItemIds.GrowthEgg || bmUnlocked.Stock[2].BuyPrice != 50000 ||
                    bmUnlocked.Stock[3].ItemId != Wild3ItemIds.Moonstone || bmUnlocked.Stock[3].BuyPrice != 50000)
                    throw new InvalidOperationException("Retail Black Market 50x prices or unlock items did not match SCUS_972.03 0x298800/0x298A80.");

                // Live Wild3World flag fallback: buying EX File Key sets flag 0x79A, awards +1 EX File Key, and removes it on rebuild.
                var fullFlagWorld = new Wild3World(Wild3World.RetailFlagCount);
                fullFlagWorld.Gella = 9_999_999;
                Wild3Shop bmLive0 = Wild3Shop.CreateRetailBlackMarket(executable, fullFlagWorld);
                if (bmLive0.Stock.Count != 3 || bmLive0.Stock[0].ItemId != Wild3ItemIds.ExFileKey || !bmLive0.Buy(fullFlagWorld, 0, 1))
                    throw new InvalidOperationException("Retail Black Market EX File Key purchase failed.");
                if (fullFlagWorld.GetItemCount(Wild3ItemIds.ExFileKey) != 1 || fullFlagWorld.TotalExFileKeys != 1 || fullFlagWorld[Wild3Shop.ExFileKeyPurchasedFlag] != 1 || fullFlagWorld[Wild3Shop.ExFileKeyAcquiredFlag] != 1)
                    throw new InvalidOperationException($"Buying Black Market EX File Key must grant exactly 1 Item #97 (no double-count: item97={fullFlagWorld.GetItemCount(Wild3ItemIds.ExFileKey)}, total={fullFlagWorld.TotalExFileKeys}) and set flags 0x79A & 0x7B1 (0x00299308..0x00299334).");
                Wild3Shop bmLive1 = Wild3Shop.CreateRetailBlackMarket(executable, fullFlagWorld);
                if (bmLive1.Stock.Count != 2)
                    throw new InvalidOperationException($"EX File Key must be hidden from Black Market once flag 0x79A is set, got {bmLive1.Stock.Count} entries.");
            }

            // Retail Filgaia World Map Slice 204 pin coordinates (STG/STGMAP.BIN Slice 204 Block 2 joined with SCUS_972.03 0x002F0860).
            {
                IReadOnlyList<Wild3WorldMapPin> pins = map.ResolveWorldMapPins(executable);
                if (pins.Count != 88)
                    throw new InvalidOperationException($"Expected 88 retail Filgaia World Map pins from Slice 204, got {pins.Count}.");
                Wild3WorldMapPin? baskar = null, bootHill = null, secretGarden = null, gobsHideout = null;
                foreach (Wild3WorldMapPin pin in pins)
                {
                    if (pin.X < 0 || pin.X > 26000 || pin.Z < 0 || pin.Z > 26000)
                        throw new InvalidOperationException($"Filgaia pin {pin.Name} coordinates out of range: ({pin.X}, {pin.Z}).");
                    if (pin.Name == "Baskar Colony") baskar = pin;
                    else if (pin.Name == "Boot Hill") bootHill = pin;
                    else if (pin.Name == "The Secret Garden") secretGarden = pin;
                    else if (pin.Name == "Gob's Hideout") gobsHideout = pin;
                }
                if (baskar is not { X: 12995, Y: -121, Z: 10965 }
                    || bootHill is not { X: 15718, Y: -100, Z: 564 }
                    || secretGarden is not { X: 17695, Y: -274, Z: 8290 }
                    || gobsHideout is not { X: 15695, Y: -98, Z: 24671 })
                    throw new InvalidOperationException($"Slice 204 landmark coordinates mismatch: Baskar={baskar}, BootHill={bootHill}, Garden={secretGarden}, Gobs={gobsHideout}.");
            }

            // Verify Wild3Map.DecodeStageTexturesByIndex decodes LZSS-packed textures (slice 0 = 49/49),
            // 1024x512 (0x80000) sheets (slice 377 = 28/28), Filgaia palette bank (slice 902 = 56/56),
            // and trailing sector-padded final textures (Boot Hill 924 = 35/35, Baskar Colony 931 = 53/53).
            foreach ((int slIdx, string slLabel, int expectedTexCount) in new[]
            {
                (0,   "outmap slice 0 (LZSS + raw + sector-padded)", 49),
                (377, "slice 377 (1024x512 0x80000 sheet)", 28),
                (902, "Filgaia Overworld texture bank slice 902", 56),
                (924, "Boot Hill slice 924", 35),
                (931, "Baskar Colony slice 931", 53),
            })
            {
                int decCount = map.DecodeStageTexturesByIndex(slIdx).Count;
                if (decCount != expectedTexCount)
                    throw new InvalidOperationException($"{slLabel} expected {expectedTexCount} decoded textures, got {decCount}.");
            }

            // Verify all 256 16x16 Planet Filgaia Overworld terrain tiles in STG/STGOUT.BIN decode with materials.
            byte[] stgOutBytes = File.ReadAllBytes(Path.Combine(root, "disc", Wild3FieldModelArchive.FieldOutFile));
            byte[] stgObjBytes = File.ReadAllBytes(Path.Combine(root, "disc", Wild3FieldModelArchive.FieldObjFile));
            var fieldArchive = new Wild3FieldModelArchive(stgOutBytes, stgObjBytes);
            int outTilesDecoded = 0, outParts = 0, outTris = 0;
            for (int ti = 0; ti < fieldArchive.OutModels.Count; ti++)
            {
                if (fieldArchive.DecodeOutTileWithMaterials(stgOutBytes, ti) is { } tm)
                {
                    outTilesDecoded++;
                    outParts += tm.Parts.Count;
                    foreach (Wild3StageModelPart tp in tm.Parts) outTris += tp.Mesh.TriangleCount;
                }
            }
            if (outTilesDecoded != 256 || outParts < 1300 || outTris < 110000)
                throw new InvalidOperationException($"STG/STGOUT.BIN expected 256/256 Filgaia tiles (>=1300 parts, >=110000 tris), got {outTilesDecoded} tiles / {outParts} parts / {outTris} tris.");

            // Retail Filgaia Overworld 301-quad encounter system (Slice 204 Block 4, SCUS_972.03 0x1F7450/0x1F7520) + 5-list L0..L4 Abyss groups.
            if (map.OverworldEncounterRate() != (500, 100))
                throw new InvalidOperationException($"Slice 204 OverworldEncounterRate expected (500,100), got {map.OverworldEncounterRate()}.");
            IReadOnlyList<Wild3OverworldEncounterQuad> owQuads = map.OverworldEncounterQuads();
            if (owQuads.Count != 301 || owQuads[252].RegionId != 36 || owQuads[253].RegionId != 37 || owQuads[300].RegionId != 50)
                throw new InvalidOperationException($"Slice 204 OverworldEncounterQuads mismatch: count={owQuads.Count}.");
            if (map.ResolveOverworldEncounterRegion(12995f, 10965f, Wild3Transport.Foot) != 1)
                throw new InvalidOperationException("Baskar Colony Foot encounter region expected 1 (Balloon).");
            if (map.ResolveOverworldEncounterRegion(14555f, 6818f, Wild3Transport.Foot) != 2)
                throw new InvalidOperationException("Midland Station Foot encounter region expected 2 (Gob).");
            if (map.ResolveOverworldEncounterRegion(15419f, 5451f, Wild3Transport.Sandcraft) != 37)
                throw new InvalidOperationException("Jolly Roger Sandcraft encounter region expected 37 (Garpike).");
            if (map.ResolveOverworldEncounterRegion(15718f, 564f, Wild3Transport.Sandcraft) != 49)
                throw new InvalidOperationException("North Sea Sandcraft encounter region expected 49 (Dune King).");
            var owWorld = new Wild3World(8192);
            var owRng = new Random(7);
            (_, _, IReadOnlyList<int> lomClear) = map.ResolveOverworldEncounterPool(12800f, 8000f, Wild3Transport.Lombardia, owWorld, Wild3EncounterInitiative.Normal, owRng);
            if (lomClear.Count != 0)
                throw new InvalidOperationException($"Lombardia flight without sky-boss flags expected 0 encounters, got {lomClear.Count}.");
            owWorld[2877] = 1; owWorld[2445] = 1; owWorld[2449] = 1;
            (_, _, IReadOnlyList<int> lomBosses) = map.ResolveOverworldEncounterPool(12800f, 8000f, Wild3Transport.Lombardia, owWorld, Wild3EncounterInitiative.Normal, owRng);
            if (!lomBosses.Contains(156) || !lomBosses.Contains(155) || !lomBosses.Contains(154))
                throw new InvalidOperationException("Lombardia sky-boss flags must inject Wyvern (#156), Sky UFO (#155), and Mothership (#154).");
            owWorld[2444] = 1;
            (_, _, IReadOnlyList<int> scPool) = map.ResolveOverworldEncounterPool(15419f, 5451f, Wild3Transport.Sandcraft, owWorld, Wild3EncounterInitiative.Normal, owRng);
            if (!scPool.Contains(1000) || !scPool.Contains(157))
                throw new InvalidOperationException("Sandcraft Jolly Roger pool with Flag[2444] must include Garpike (#1000) and Sea UFO (#157).");
            owWorld[2579] = 1;
            (_, _, IReadOnlyList<int> dunePool) = map.ResolveOverworldEncounterPool(19560f, 9580f, Wild3Transport.Foot, owWorld, Wild3EncounterInitiative.Normal, owRng);
            if (!dunePool.Contains(63))
                throw new InvalidOperationException("Dune Canyon Foot pool with Flag[2579] must include Diobarg (#63).");
            Wild3EncounterGroup? abyssG1 = map.EncounterGroup(map.Slices[262], 1);
            if (abyssG1 is null || abyssG1.AltWeight0 != 50 || abyssG1.Lists[4].Count != 41)
                throw new InvalidOperationException("Abyss Slice 262 group 1 expected AltWeight0=50 and 41 L4 formations.");

            // Verify all 15/15 shared field objects in STG/STGOBJ.BIN (tools, dolls, horses, crate, radar) decode with non-zero 3D extents.
            for (int oi = 0; oi < 15; oi++)
            {
                Wild3MonsterMesh[] objFrames = Wild3MonsterArchive.DecodeStgObjAnimation(stgObjBytes, oi, sampleCount: 4);
                if (objFrames.Length == 0 || objFrames[0].Vertices.Length == 0 || objFrames[0].Indices.Length == 0)
                    throw new InvalidOperationException($"STG/STGOBJ.BIN object {oi} failed to decode.");
                float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
                foreach (Wild3MonsterVertex v in objFrames[0].Vertices)
                {
                    if (v.X < minX) minX = v.X; if (v.X > maxX) maxX = v.X;
                    if (v.Y < minY) minY = v.Y; if (v.Y > maxY) maxY = v.Y;
                    if (v.Z < minZ) minZ = v.Z; if (v.Z > maxZ) maxZ = v.Z;
                }
                float maxDim = MathF.Max(maxX - minX, MathF.Max(maxY - minY, maxZ - minZ));
                if (maxDim <= 0.1f)
                    throw new InvalidOperationException($"STG/STGOBJ.BIN object {oi} collapsed to zero extent ({maxDim}).");
            }

            // Retail STG/STGMAP.BIN Block 1 (0x00663F50..0x00663F8E): GS fog, initial camera yaw, target Y, surface kind, floor number.
            int fogSlices = 0, yawSlices = 0, surfaceSlices = 0, floorSlices = 0;
            foreach (Wild3MapSlice s in map.Slices)
            {
                Wild3StageEnvironment env = map.StageEnvironment(s);
                if (env.HasFog) fogSlices++;
                if (env.InitialCameraYaw != 0) yawSlices++;
                if (env.SurfaceKind != 0) surfaceSlices++;
                if (env.FloorNumber != 0) floorSlices++;
            }
            if (fogSlices != 55 || yawSlices != 139 || surfaceSlices != 281 || floorSlices != 779)
                throw new InvalidOperationException($"STG/STGMAP.BIN Block 1 counts mismatch: fog={fogSlices} yaw={yawSlices} surface={surfaceSlices} floor={floorSlices} (expected 55/139/281/779).");
            Wild3StageEnvironment bootHillEnv = map.StageEnvironment(map.Slices[924]);
            if (!bootHillEnv.HasFog || bootHillEnv.FogR != 212 || bootHillEnv.FogG != 193 || bootHillEnv.FogB != 184 || bootHillEnv.FogDivisor != 40 || bootHillEnv.CameraTargetOffsetY != -80 || bootHillEnv.FloorNumber != 1)
                throw new InvalidOperationException($"Boot Hill (slice 924) Block 1 mismatch: {bootHillEnv}.");
            Wild3StageEnvironment baskarEnv = map.StageEnvironment(map.Slices[931]);
            if (!baskarEnv.HasFog || baskarEnv.FogR != 180 || baskarEnv.FogG != 200 || baskarEnv.FogB != 210 || baskarEnv.FogDivisor != 36)
                throw new InvalidOperationException($"Baskar Colony (slice 931) Block 1 mismatch: {baskarEnv}.");
            Wild3StageEnvironment overworldEnv = map.StageEnvironment(map.Slices[902]);
            if (!overworldEnv.HasFog || overworldEnv.FogR != 255 || overworldEnv.FogG != 195 || overworldEnv.FogB != 126 || overworldEnv.FogDivisor != 58)
                throw new InvalidOperationException($"Filgaia Dusk (slice 902) Block 1 mismatch: {overworldEnv}.");
            Wild3StageEnvironment hideoutEnv = map.StageEnvironment(map.Slices[7]);
            if (hideoutEnv.HasFog || hideoutEnv.FloorNumber != 13)
                throw new InvalidOperationException($"Gob's Hideout (slice 7) Block 1 mismatch: {hideoutEnv}.");
            Wild3StageEnvironment angledEnv = map.StageEnvironment(map.Slices[101]);
            if (angledEnv.InitialCameraYaw != 512 || angledEnv.FloorNumber != 1)
                throw new InvalidOperationException($"Slice 101 Block 1 initial yaw/floor mismatch: {angledEnv}.");

            // Retail STG/STGMAP.BIN Block 17 (SCUS_972.03 0x00161394..0x0016145C): 7,125 valid 213/ANM Drifter story-cutscene tracks (slots 56+) across 201 slices.
            int blk17Slices = 0, blk17ValidTracks = 0;
            foreach (Wild3MapSlice s in map.Slices)
            {
                int sliceTotal = 0;
                for (int d = 0; d < 4; d++)
                {
                    int c = map.SliceDrifterAnimCount(s, d);
                    sliceTotal += c;
                    for (int k = 0; k < c; k++)
                        if (map.TryReadSliceDrifterAnim(s, d, Wild3Map.SliceCutsceneAnimBaseSlot + k, out _, out int fc) && fc > 0)
                            blk17ValidTracks++;
                }
                if (sliceTotal > 0) blk17Slices++;
            }
            if (blk17Slices != 201 || blk17ValidTracks < 7125)
                throw new InvalidOperationException($"STG/STGMAP.BIN Block 17 cutscene anims mismatch: slices={blk17Slices} valid={blk17ValidTracks} (expected 201 slices, >=7125 tracks).");
            if (map.SliceDrifterAnimCount(map.Slices[906], 0) != 10
                || map.SliceDrifterAnimCount(map.Slices[910], 0) != 15
                || map.SliceDrifterAnimCount(map.Slices[910], 1) != 7
                || map.SliceDrifterAnimCount(map.Slices[910], 2) != 7
                || map.SliceDrifterAnimCount(map.Slices[910], 3) != 9
                || !map.TryReadSliceDrifterAnim(map.Slices[906], 0, 56, out _, out int f906) || f906 != 120)
                throw new InvalidOperationException("Opening train (slices 906/910) Block 17 Drifter animation counts/frame count mismatch.");

            // Retail 8-surface footstep SShd SFX table (SCUS_972.03 0x002F2520) verified against SYS/SYS.BIN SShd tracks.
            if (executable.SurfaceFootsteps.Count != Wild3Executable.SurfaceFootstepCount
                || executable.SurfaceFootsteps[0] != new Wild3SurfaceFootstepSfx(0x8012, 0x8024, 0x801A, 0x804C)
                || executable.SurfaceFootsteps[2] != new Wild3SurfaceFootstepSfx(0x8014, 0x802E, 0x801C, 0x802E)
                || executable.SurfaceFootsteps[7] != new Wild3SurfaceFootstepSfx(0x8022, 0x8074, 0x8023, 0x8079))
                throw new InvalidOperationException("Retail 0x002F2520 surface footstep SFX table mismatch.");
            var sysSfxBank = new Wild3SfxBank(File.ReadAllBytes(Path.Combine(root, "disc", Wild3SfxBank.File)));
            foreach (Wild3SurfaceFootstepSfx row in executable.SurfaceFootsteps)
            {
                foreach (int sfxId in new[] { row.WalkSfxA, row.WalkSfxB, row.RunSfxA, row.RunSfxB })
                {
                    byte[] pcm = sysSfxBank.DecodeTrackPcm16(sfxId & 0x0FFF);
                    if (pcm.Length == 0)
                        throw new InvalidOperationException($"Footstep SShd SFX 0x{sfxId:X4} produced empty PCM16.");
                }
            }

            // Retail STG/STGMAP.BIN Block 19 (SCUS_972.03 0x001C448C..0x001E0998): 136 slices, 369 (20-seq desc + 256x256 sheet) slots, 24,823 keyframes.
            int blk19Slices = 0, blk19Slots = 0, blk19Seqs = 0, blk19Kfs = 0;
            foreach (Wild3MapSlice s in map.Slices)
            {
                IReadOnlyList<Wild3DynamicTextureSlot> dSlots = map.DynamicTextureSlots(s);
                if (dSlots.Count > 0) blk19Slices++;
                blk19Slots += dSlots.Count;
                foreach (Wild3DynamicTextureSlot ds in dSlots)
                {
                    blk19Seqs += ds.Sequences.Count;
                    blk19Kfs += ds.Keyframes.Count;
                }
            }
            if (blk19Slices != 136 || blk19Slots != 369 || blk19Seqs != 7380 || blk19Kfs != 24823)
                throw new InvalidOperationException($"STG/STGMAP.BIN Block 19 mismatch: slices={blk19Slices} slots={blk19Slots} seqs={blk19Seqs} kfs={blk19Kfs} (expected 136/369/7380/24823).");
            Wild3StageTexture? s910Face = map.DecodeDynamicTextureSheet(map.Slices[910], 0, 0);
            if (s910Face is not { Width: 256, Height: 256 } || s910Face.Value.RgbaPixels.Length != 256 * 256 * 4)
                throw new InvalidOperationException("Slice 910 Block 19 facial/dynamic texture sheet 0 failed to decode.");
            Wild3DynamicTextureSlot s910Slot = map.DynamicTextureSlots(map.Slices[910])[0];
            if (Wild3Map.SampleDynamicTextureTile(s910Slot, 0, 0) != 0
                || Wild3Map.SampleDynamicTextureTile(s910Slot, 0, 1) != 1
                || Wild3Map.SampleDynamicTextureTile(s910Slot, 0, 4) != 2
                || Wild3Map.SampleDynamicTextureTile(s910Slot, 0, 7) != 1
                || Wild3Map.SampleDynamicTextureTile(s910Slot, 0, 10) != 0
                || Wild3Map.SampleDynamicTextureTile(s910Slot, 0, 152) != 1)
                throw new InvalidOperationException("Slice 910 Block 19 seq[0] 60Hz eye-blink timeline mismatch.");
            for (int t = 0; t < 16; t++)
                if (map.DecodeDynamicTextureTile(map.Slices[910], 0, t, 0) is not { Length: 64 * 64 * 4 })
                    throw new InvalidOperationException($"Slice 910 Block 19 64x64 tile {t} failed to decode.");

            // Retail BTL/BTLANM.BIN sector table (SCUS_972.03 0x002E8EE8: Foot 0..801, Vehicle 801..992, Horseback 992..1874),
            // 4 Drifter steed coats (HeaderSlots 0/18/21/24), SYS[11]+pal10 ARM weapons, and all 44 Horseback battle clips.
            if (executable.BattleAnimSectors(0) != (0, 801)
                || executable.BattleAnimSectors(1) != (801, 992)
                || executable.BattleAnimSectors(2) != (992, 1874))
                throw new InvalidOperationException("Retail 0x002E8EE8 BTL/BTLANM.BIN slice sector table mismatch.");
            var sysArc = new Wild3SysArchive(File.ReadAllBytes(Path.Combine(root, "disc", Wild3SysArchive.File)));
            if (sysArc.DecodeDrifterArmsTextureRgba().Length != 256 * 256 * 4)
                throw new InvalidOperationException("SYS/SYS.BIN block 11 + palette 10 ARM weapon texture failed to decode.");
            using (FileStream btlAnmFs = File.OpenRead(Path.Combine(root, "disc", Wild3BattleEffectArchive.BattleEffectFile)))
            using (FileStream j00Fs = File.OpenRead(Path.Combine(root, "disc", "SYS", "J00.BIN")))
            {
                var btlEff = new Wild3BattleEffectArchive(btlAnmFs);
                for (int d = 0; d < 4; d++)
                {
                    if (btlEff.DecodeDrifterHorseTexture(btlAnmFs, d) is not { Width: 128, Height: 128 } ht || ht.RgbaPixels.Length != 128 * 128 * 4)
                        throw new InvalidOperationException($"BTL/BTLANM.BIN Drifter {d} steed texture failed to decode.");
                }
                if (Wild3MonsterArchive.MapFootToHorsebackBattleClip(Wild3DrifterBattleClip.Idle) != 0
                    || Wild3MonsterArchive.MapFootToHorsebackBattleClip(Wild3DrifterBattleClip.Idle, stationary: true) != 1
                    || Wild3MonsterArchive.MapFootToHorsebackBattleClip(Wild3DrifterBattleClip.Hurt) != 3
                    || Wild3MonsterArchive.MapFootToHorsebackBattleClip(Wild3DrifterBattleClip.Shoot) != 4
                    || Wild3MonsterArchive.MapFootToHorsebackBattleClip(Wild3DrifterBattleClip.Victory) != 6
                    || Wild3MonsterArchive.MapFootToHorsebackBattleClip(Wild3DrifterBattleClip.Arcana) != 7
                    || Wild3MonsterArchive.MapFootToHorsebackBattleClip(Wild3DrifterBattleClip.Ready) != 8
                    || Wild3MonsterArchive.MapFootToHorsebackBattleClip(Wild3DrifterBattleClip.LowHp) != 9
                    || Wild3MonsterArchive.MapFootToHorsebackBattleClip(Wild3DrifterBattleClip.Dodge) != 10)
                    throw new InvalidOperationException("SCUS_972.03 0x004DB010 Foot->Horseback clip translation mismatch.");
                int hbDecoded = 0;
                for (int d = 0; d < 4; d++)
                {
                    Wild3MonsterMesh[] foot = Wild3MonsterArchive.DecodeDrifterBattleClip(j00Fs, btlAnmFs, d, Wild3DrifterBattleClip.Idle, sampleCount: 1);
                    if (foot.Length == 0 || !foot[0].Vertices.Any(v => v.TextureSlot == 0) || !foot[0].Vertices.Any(v => v.TextureSlot == 1))
                        throw new InvalidOperationException($"Foot Drifter {d} missing multi-material Body(0)+ARMs(1) texture slots.");
                    for (int c = 0; c < 11; c++)
                    {
                        Wild3MonsterMesh[] hb = Wild3MonsterArchive.DecodeDrifterHorsebackBattleClip(executable, btlAnmFs, d, c, sampleCount: 1);
                        if (hb.Length == 0 || hb[0].TriangleCount == 0)
                            throw new InvalidOperationException($"Horseback Drifter {d} clip {c} failed to decode.");
                        if (c == 0 && (!hb[0].Vertices.Any(v => v.TextureSlot == 0) || !hb[0].Vertices.Any(v => v.TextureSlot == 1) || !hb[0].Vertices.Any(v => v.TextureSlot == 2)))
                            throw new InvalidOperationException($"Horseback Drifter {d} missing Steed(0)+Body(1)+ARMs(2) texture slots.");
                        hbDecoded++;
                    }
                }
                if (hbDecoded != 44)
                    throw new InvalidOperationException($"Expected 44/44 Horseback clips, got {hbDecoded}.");
            }

            // Retail STG/STGMAP.BIN Block 20 live 60Hz stage palette-cycling animations (SCUS_972.03 0x00163050..0x0014C440):
            // 951/962 slices with active texture bindings, 985 texture bindings, 20,135 channels, 222,759 keyframes.
            int blk20Slices = 0, blk20Bindings = 0, blk20Channels = 0, blk20Kfs = 0;
            foreach (Wild3MapSlice s in map.Slices)
            {
                IReadOnlyList<Wild3StagePaletteAnim> panims = map.StagePaletteAnimations(s);
                if (panims.Count > 0) blk20Slices++;
                blk20Bindings += panims.Count;
                foreach (Wild3StagePaletteAnim pa in panims)
                {
                    blk20Channels += pa.Channels.Count;
                    foreach (Wild3PaletteAnimChannel ch in pa.Channels)
                        blk20Kfs += ch.Keyframes.Count;
                }
            }
            if (blk20Slices != 951 || blk20Bindings != 985 || blk20Channels < 19000 || blk20Kfs < 200000)
                throw new InvalidOperationException($"STG/STGMAP.BIN Block 20 mismatch: slices={blk20Slices} bindings={blk20Bindings} ch={blk20Channels} kfs={blk20Kfs}.");
            // Verify Gob's Hideout room 7 (slice 7, tex 11) renders distinct animated RGBA frames at 60Hz.
            IReadOnlyList<Wild3StagePaletteAnim> s7Anims = map.StagePaletteAnimations(map.Slices[7]);
            if (s7Anims.Count != 1 || s7Anims[0].TextureIndex != 11
                || !map.TryReadStageTextureIndexed(7, 11, out int s7W, out int s7H, out byte[] s7Raw, out byte[] s7Pal))
                throw new InvalidOperationException("Slice 7 Block 20 palette-cycling texture 11 failed to decode.");
            if (s7Anims[0].Channels.Count != 21 || s7Anims[0].Channels[0].ColorIndex != 2 || s7Anims[0].Channels[0].Keyframes.Count != 11)
                throw new InvalidOperationException($"Slice 7 Block 20 header mismatch: ch={s7Anims[0].Channels.Count}.");
            var sample0 = Wild3Map.SamplePaletteAnimChannel(s7Anims[0].Channels[0], 0);
            var sample58 = Wild3Map.SamplePaletteAnimChannel(s7Anims[0].Channels[0], 58);
            if (sample0 != (0, 0x80, 0x80, 0x80) || sample58 != (5, 0xF8, 0xF8, 0xF8))
                throw new InvalidOperationException($"Slice 7 Block 20 glint timeline mismatch: f0={sample0} f58={sample58}.");
            byte[] f0 = new byte[s7W * s7H * 4], f58 = new byte[s7W * s7H * 4];
            Wild3Map.RenderStagePaletteAnimFrame(s7Raw, s7Pal, s7Anims[0], 0, f0);
            Wild3Map.RenderStagePaletteAnimFrame(s7Raw, s7Pal, s7Anims[0], 58, f58);
            if (f0.AsSpan().SequenceEqual(f58))
                throw new InvalidOperationException("Slice 7 Block 20 palette-cycling frame 0 and peak frame 58 produced identical pixels.");

            // Retail STG/STGMAP.BIN Block 18 billboard sprite animation banks (SCUS_972.03 0x00161EE0 / 0x0017BA30..0x0017C1F0):
            // completes 22/22 blocks of STG/STGMAP.BIN (344/962 slices, 374 banks, 567 sequences, 8,831 quads).
            int blk18Slices = 0, blk18Banks = 0, blk18Seqs = 0, blk18Quads = 0;
            foreach (Wild3MapSlice s in map.Slices)
            {
                IReadOnlyList<Wild3SpriteAnimBank> banks = map.StageSpriteAnimBanks(s);
                if (banks.Count > 0) blk18Slices++;
                blk18Banks += banks.Count;
                foreach (Wild3SpriteAnimBank b in banks)
                {
                    blk18Seqs += b.Sequences.Count;
                    blk18Quads += b.Quads.Count;
                }
            }
            if (blk18Slices < 340 || blk18Banks < 370 || blk18Seqs < 560 || blk18Quads < 8800)
                throw new InvalidOperationException($"STG/STGMAP.BIN Block 18 mismatch: slices={blk18Slices} banks={blk18Banks} seqs={blk18Seqs} quads={blk18Quads}.");
            IReadOnlyList<Wild3SpriteAnimBank> s7Sprites = map.StageSpriteAnimBanks(map.Slices[7]);
            if (s7Sprites.Count != 1 || s7Sprites[0].Quads.Count != 2)
                throw new InvalidOperationException($"Slice 7 Block 18 torch flame mismatch: banks={s7Sprites.Count}.");
            var sp0 = s7Sprites[0].SampleFrame(0, 0);
            var sp2 = s7Sprites[0].SampleFrame(0, 2);
            if (!sp0.Visible || !sp2.Visible || sp0.ActiveQuads[0].U0 != 0 || sp2.ActiveQuads[0].U0 != 32)
                throw new InvalidOperationException($"Slice 7 Block 18 sampling mismatch: f0={sp0.ActiveQuads[0].U0} f2={sp2.ActiveQuads[0].U0}.");
            int s7FlameTex = map.ResolveStageSpriteTextureIndex(map.Slices[7], s7Sprites[0]);
            IReadOnlyList<Wild3SpriteAnimBank> s8Sprites = map.StageSpriteAnimBanks(map.Slices[8]);
            int s8FlameTex = s8Sprites.Count > 0 ? map.ResolveStageSpriteTextureIndex(map.Slices[8], s8Sprites[0]) : -1;
            if (s7FlameTex != 14 || s8FlameTex != 10)
                throw new InvalidOperationException($"Block 18 torch texture resolution mismatch: slice7={s7FlameTex} (expected 14), slice8={s8FlameTex} (expected 10).");

            // Retail BTL/BTLANM.BIN Slice 0 shared battle VFX sprite banks ([197..201, 204]), 16-frame 256x256 Fireball sheet ([202..203]),
            // and 15-bone 61-frame 2-surface 3D Battle Treasure Chest ([178..190], SCUS_972.03 0x001673D4..0x00167790).
            string btlAnmFilePath = Path.Combine(root, "disc", Wild3BattleEffectArchive.BattleEffectFile);
            if (File.Exists(btlAnmFilePath))
            {
                using FileStream btlStream = File.OpenRead(btlAnmFilePath);
                var btlEff = new Wild3BattleEffectArchive(btlStream);
                foreach (int slot in Wild3BattleEffectArchive.BattleSpriteAnimBankSlots)
                {
                    if (btlEff.DecodeBattleSpriteAnimBank(btlStream, slot) is not { Quads.Count: > 0 })
                        throw new InvalidOperationException($"BTL/BTLANM.BIN Slice 0 sprite anim bank slot {slot} failed to decode.");
                }
                Wild3SpriteAnimBank fbBank = btlEff.DecodeBattleSpriteAnimBank(btlStream, Wild3BattleEffectArchive.BattleFireballSpriteBankSlot)
                    ?? throw new InvalidOperationException("BTL/BTLANM.BIN fireball sprite bank [204] missing.");
                if (fbBank.Quads.Count != 16 || fbBank.Keys.Count != 17)
                    throw new InvalidOperationException($"Fireball sprite bank [204] mismatch: quads={fbBank.Quads.Count} keys={fbBank.Keys.Count}.");
                var fbTex = btlEff.DecodeBattleFireballSheet(btlStream)
                    ?? throw new InvalidOperationException("BTL/BTLANM.BIN fireball texture [202..203] failed to decode.");
                if (fbTex.Width != 256 || fbTex.Height != 256 || fbTex.RgbaPixels.Length != 256 * 256 * 4)
                    throw new InvalidOperationException($"Fireball sheet dimensions mismatch: {fbTex.Width}x{fbTex.Height}.");
                for (int p = 0; p < 4; p++)
                {
                    var ct = btlEff.DecodeBattleChestTexture(btlStream, p)
                        ?? throw new InvalidOperationException($"Battle chest texture part {p} failed to decode.");
                    if (ct.Width != 64 || ct.Height != 64)
                        throw new InvalidOperationException($"Battle chest texture part {p} size mismatch: {ct.Width}x{ct.Height}.");
                }
                Wild3MonsterMesh[] chestFrames = Wild3MonsterArchive.DecodeBattleTreasureChestClip(btlStream, 12);
                if (chestFrames.Length != 12 || chestFrames[0].TriangleCount == 0
                    || !chestFrames[0].Vertices.Any(v => v.TextureSlot == 0)
                    || !chestFrames[0].Vertices.Any(v => v.TextureSlot == 1))
                    throw new InvalidOperationException($"Battle Treasure Chest [186..190] decode mismatch: frames={chestFrames.Length}.");
                bool chestMoved = false;
                for (int vi = 0; vi < Math.Min(chestFrames[0].Vertices.Length, chestFrames[6].Vertices.Length); vi++)
                {
                    var a = chestFrames[0].Vertices[vi];
                    var b = chestFrames[6].Vertices[vi];
                    if (MathF.Abs(a.X - b.X) + MathF.Abs(a.Y - b.Y) + MathF.Abs(a.Z - b.Z) > 0.5f) { chestMoved = true; break; }
                }
                if (!chestMoved)
                    throw new InvalidOperationException("Battle Treasure Chest [186..190] did not animate between frame 0 and frame 6.");
                // Retail 256x256 4bpp battle VFX sheets (Slots 6, 9, 15, 27) & composite colored 3D Status Icons (Slot 9 + Bank [199]).
                foreach (int vfxSlot in new[] { Wild3BattleEffectArchive.BattleGuardMuzzleSlot, Wild3BattleEffectArchive.BattleStatusIconsSlot, Wild3BattleEffectArchive.BattleGunsmokeSlot, Wild3BattleEffectArchive.BattleFirePillarSlot })
                {
                    if (btlEff.Decode4BppBattleSheet(btlStream, vfxSlot, 0) is not { Width: 256, Height: 256 } sheet || sheet.RgbaPixels.Length != 256 * 256 * 4)
                        throw new InvalidOperationException($"BTL/BTLANM.BIN 4bpp VFX sheet slot {vfxSlot} failed to decode.");
                }
                var statusSheet = btlEff.DecodeBattleStatusIconSheet(btlStream)
                    ?? throw new InvalidOperationException("BTL/BTLANM.BIN composite Status Icon sheet (Slot 9 + Bank [199]) failed to decode.");
                if (Wild3BattleEffectArchive.ResolveStatusIconSequence(Wild3Status.Confusion) != 0
                    || Wild3BattleEffectArchive.ResolveStatusIconSequence(Wild3Status.Disease) != 1
                    || Wild3BattleEffectArchive.ResolveStatusIconSequence(Wild3Status.Glass) != 2
                    || Wild3BattleEffectArchive.ResolveStatusIconSequence(Wild3Status.Sleep) != 3
                    || Wild3BattleEffectArchive.ResolveStatusIconSequence(Wild3Status.Amnesia) != 4
                    || Wild3BattleEffectArchive.ResolveStatusIconSequence(Wild3Status.Paralysis) != 5
                    || Wild3BattleEffectArchive.ResolveStatusIconSequence(Wild3Status.Poison) != 6)
                    throw new InvalidOperationException("Retail Status Icon Bank [199] sequence mapping mismatch.");
                bool hasColoredStatus = false;
                for (int pi = 0; pi < statusSheet.RgbaPixels.Length; pi += 4)
                    if (statusSheet.RgbaPixels[pi + 3] > 200 && (statusSheet.RgbaPixels[pi] != statusSheet.RgbaPixels[pi + 1] || statusSheet.RgbaPixels[pi] != statusSheet.RgbaPixels[pi + 2]))
                    { hasColoredStatus = true; break; }
                if (!hasColoredStatus)
                    throw new InvalidOperationException("Composite Status Icon sheet had no colored non-grayscale pixels.");
                var lvlScaling = btlEff.DecodeLevelScalingTable(btlStream);
                if (lvlScaling.Count != 100
                    || lvlScaling[0].Hp != 150 || lvlScaling[0].Atp != 69 || lvlScaling[0].Eva != 69 || lvlScaling[0].ParamA != 1
                    || lvlScaling[99].Hp != 15000 || lvlScaling[99].Atp != 500 || lvlScaling[99].Eva != 250 || lvlScaling[99].ParamA != 100)
                    throw new InvalidOperationException($"BTL/BTLANM.BIN Slot 191 level scaling table mismatch (count={lvlScaling.Count}).");
                var diffProfiles = btlEff.DecodeBattleDifficultyProfiles(btlStream);
                if (diffProfiles.Count != 4
                    || diffProfiles[0].BaseHp != 1000 || diffProfiles[0].WeightA != 100 || diffProfiles[0].WeightB != 40 || diffProfiles[0].FormCount != 4
                    || diffProfiles[3].BaseHp != 1000 || diffProfiles[3].WeightA != 40 || diffProfiles[3].WeightB != 10 || diffProfiles[3].FormCount != 4)
                    throw new InvalidOperationException($"BTL/BTLANM.BIN Slots 30..33 battle difficulty profile mismatch (count={diffProfiles.Count}).");
                foreach (int sheetSlot in new[] { Wild3BattleEffectArchive.BattleGlowLightSlot, Wild3BattleEffectArchive.BattleSkyIceSlot })
                {
                    int entryIdx = -1;
                    for (int ei = 0; ei < btlEff.Textures.Count; ei++)
                        if (btlEff.Textures[ei].HeaderSlot == sheetSlot) { entryIdx = ei; break; }
                    if (entryIdx < 0 || btlEff.DecodeTexture(btlStream, entryIdx) is not { Width: 256, Height: 256 })
                        throw new InvalidOperationException($"BTL/BTLANM.BIN 8bpp VFX sheet slot {sheetSlot} failed to decode.");
                }
            }
            // Complete 35/35 retail DVD archive decoding: BTL/BTLOVR.BIN (192 x 0x20000 MWo3 battle-effect overlays at 0x01980000).
            string ovrPath = Path.Combine(root, "disc", Wild3BattleOverlayArchive.File);
            using (FileStream ovrStream = File.OpenRead(ovrPath))
            {
                Wild3BattleOverlayArchive ovr = Wild3BattleOverlayArchive.Open(ovrStream);
                if (ovr.Headers.Count != 192
                    || ovr.Headers[0].Name != "batlo010.bin" || ovr.Headers[0].Kind != 94
                    || ovr.Headers[16].Name != "batlo026.bin" || ovr.Headers[191].Name != "batlo000.bin" || ovr.Headers[191].Kind != 84)
                    throw new InvalidOperationException($"BTL/BTLOVR.BIN header mismatch: count={ovr.Headers.Count}, [0]={ovr.Headers[0].Name}, [191]={ovr.Headers[191].Name}.");
                int timedCount = 0, sfxCount = 0, spriteBankCount = 0;
                for (int oi = 0; oi < ovr.Headers.Count; oi++)
                {
                    Wild3BattleOverlayCue cue = ovr.ReadCue(ovrStream, oi)
                        ?? throw new InvalidOperationException($"BTL/BTLOVR.BIN ReadCue({oi}) returned null.");
                    if (cue.TimelineFrames > 0) timedCount++;
                    if (cue.SfxIds.Count > 0) sfxCount++;
                    if (cue.UsesSpriteAnimBank) spriteBankCount++;
                }
                if (timedCount < 140 || sfxCount < 120 || spriteBankCount < 70)
                    throw new InvalidOperationException($"BTL/BTLOVR.BIN cue audit too low: timed={timedCount}, sfx={sfxCount}, spriteBank={spriteBankCount}.");
            }
            // Complete 77/77 BTL/BTLDMEP.BIN battle-map programs, 72/72 SCUS_972.03 0x00170E70 GS fog presets,
            // and 77/77 multi-model + embedded Wild3SpriteAnimBank BTL/BTLDMED.BIN battle arenas.
            string dmepPath = Path.Combine(root, "disc", Wild3BattleMapProgramArchive.File);
            using (FileStream dmepStream = File.OpenRead(dmepPath))
            {
                Wild3BattleMapProgramArchive dmep = Wild3BattleMapProgramArchive.Open(dmepStream);
                if (dmep.Headers.Count != Wild3Executable.BattleMapCount)
                    throw new InvalidOperationException($"BTL/BTLDMEP.BIN expected 77 headers, got {dmep.Headers.Count}.");
                var distinctKinds = new System.Collections.Generic.HashSet<uint>();
                int spriteProgCount = 0;
                for (int mi = 0; mi < Wild3Executable.BattleMapCount; mi++)
                {
                    Wild3BattleMapProgramInfo info = dmep.ReadInfo(dmepStream, mi, executable);
                    distinctKinds.Add(info.Kind);
                    if (info.UsesSpriteAnimBank) spriteProgCount++;
                }
                if (distinctKinds.Count != 10 || spriteProgCount < 25)
                    throw new InvalidOperationException($"BTL/BTLDMEP.BIN audit mismatch: kinds={distinctKinds.Count}, spriteProgs={spriteProgCount}.");
                Wild3BattleMapProgramInfo info1 = dmep.ReadInfo(dmepStream, 1, executable);
                Wild3BattleMapProgramInfo info3 = dmep.ReadInfo(dmepStream, 3, executable);
                Wild3BattleMapProgramInfo info6 = dmep.ReadInfo(dmepStream, 6, executable);
                Wild3BattleMapProgramInfo info11 = dmep.ReadInfo(dmepStream, 11, executable);
                Wild3BattleMapProgramInfo info43 = dmep.ReadInfo(dmepStream, 43, executable);
                if (!info1.IsTrainChase || info1.Name != "batld05.bin"
                    || !info3.IsSandcraftSea || info3.Name != "batldsnd.bin"
                    || info6.Kind != Wild3BattleMapProgramArchive.KindAmbientSprites || !info6.UsesSpriteAnimBank || !info6.CallsFogSwitch
                    || !info11.IsAerialSky || info11.Name != "batldrnv.bin"
                    || !info43.IsHorsebackChase || info43.Name != "batldhse.bin")
                    throw new InvalidOperationException($"BTL/BTLDMEP.BIN spotlight info mismatch: m1={info1}, m3={info3}, m6={info6}, m11={info11}, m43={info43}.");
            }
            int foggedMaps = 0;
            for (int mi = 0; mi < Wild3Executable.BattleMapFogPresetCount; mi++)
                if (executable.BattleMapFog(mi).Enabled) foggedMaps++;
            Wild3BattleMapFog fog1 = executable.BattleMapFog(1);
            Wild3BattleMapFog fog6 = executable.BattleMapFog(6);
            Wild3BattleMapFog fog28 = executable.BattleMapFog(28);
            Wild3BattleMapFog fog43 = executable.BattleMapFog(43);
            Wild3BattleMapFog fog62 = executable.BattleMapFog(62);
            Wild3BattleMapFog fog63 = executable.BattleMapFog(63);
            if (foggedMaps != 62
                || fog1 != new Wild3BattleMapFog(true, 0, 18, 32, 36)
                || fog6.Enabled
                || fog28 != new Wild3BattleMapFog(true, 152, 174, 190, 38)
                || fog43 != new Wild3BattleMapFog(true, 228, 198, 154, 42)
                || fog62 != new Wild3BattleMapFog(true, 254, 172, 234, 52)
                || fog63 != new Wild3BattleMapFog(true, 8, 72, 152, 106))
                throw new InvalidOperationException($"SCUS_972.03 0x00170E70 battle fog preset mismatch: fogged={foggedMaps}, f1={fog1}, f6={fog6}, f28={fog28}, f43={fog43}, f62={fog62}, f63={fog63}.");

            string dmedPath = Path.Combine(root, "disc", Wild3BattleMap.File);
            using (FileStream dmedStream = File.OpenRead(dmedPath))
            {
                int multiModelMaps = 0, spriteBankMaps = 0;
                for (int mi = 0; mi < Wild3Executable.BattleMapCount; mi++)
                {
                    (int First, int End) sec = executable.BattleMapSectors(mi)
                        ?? throw new InvalidOperationException($"Missing battle map sectors for map {mi}.");
                    Wild3BattleMap bmap = Wild3BattleMap.Read(dmedStream, sec);
                    if (bmap.Models.Count > 1) multiModelMaps++;
                    if (bmap.SpriteAnimBanks.Count > 0) spriteBankMaps++;
                    if (mi == 1 && bmap.Models.Count != 6)
                        throw new InvalidOperationException($"Train battle map 1 expected 6 models, got {bmap.Models.Count}.");
                    if (mi == 3 && (bmap.Models.Count != 3 || bmap.Model.Parts.Sum(p => p.Mesh.TriangleCount) < 1000))
                        throw new InvalidOperationException($"Sandcraft battle map 3 primary Sea of Sand arena mismatch (models={bmap.Models.Count}, tris={bmap.Model.Parts.Sum(p => p.Mesh.TriangleCount)}).");
                    if (mi == 6 && (bmap.SpriteAnimBanks.Count != 1 || bmap.ResolveSpriteBankTextureIndex(bmap.SpriteAnimBanks[0]) != 15))
                        throw new InvalidOperationException($"Gob's Hideout map 6 expected 1 torch sprite bank on tex 15 (banks={bmap.SpriteAnimBanks.Count}).");
                    if (mi == 11 && (bmap.Textures.Count != 5 || bmap.SpriteAnimBanks.Count != 4))
                        throw new InvalidOperationException($"Lombardia map 11 expected 5 sky textures + 4 cloud sprite banks, got tex={bmap.Textures.Count}, banks={bmap.SpriteAnimBanks.Count}.");
                    if (mi == 14 && (bmap.Models.Count != 2 || bmap.Model.Parts.Sum(p => p.Mesh.TriangleCount) < 1500))
                        throw new InvalidOperationException($"Dungeon map 14 primary arena mismatch (models={bmap.Models.Count}, tris={bmap.Model.Parts.Sum(p => p.Mesh.TriangleCount)}).");
                    if (mi == 43 && bmap.Models.Count != 6)
                        throw new InvalidOperationException($"Horseback map 43 expected 6 models (horizon + 5 road strips), got {bmap.Models.Count}.");
                    if (mi == 53 && (bmap.Models.Count != 2 || bmap.Model.Parts.Sum(p => p.Mesh.TriangleCount) < 2000))
                        throw new InvalidOperationException($"Boss map 53 primary arena mismatch (models={bmap.Models.Count}, tris={bmap.Model.Parts.Sum(p => p.Mesh.TriangleCount)}).");
                }
                if (multiModelMaps != 13 || spriteBankMaps != 20)
                    throw new InvalidOperationException($"BTL/BTLDMED.BIN 77-map audit mismatch: multiModelMaps={multiModelMaps} (expected 13), spriteBankMaps={spriteBankMaps} (expected 20).");
            }
            // Multi-surface STG/STGMAP.BIN blk[16] rigged NPC texture remap (blk[0] 0x30-byte rows + draw-table TextureSlots).
            if (map.ActorModel(map.Slices[906], 0) is not { TextureSlots: { Count: 5 } slots906 } || slots906[0] != 16 || slots906[4] != 20)
                throw new InvalidOperationException($"Slice 906 slot 0 expected 5 blk[0] texture slots [16..20].");
            if (map.ActorModel(map.Slices[910], 5) is not { TextureSlots: { Count: 2 } slots910 } || slots910[0] != 14 || slots910[1] != 15)
                throw new InvalidOperationException($"Slice 910 slot 5 expected 2 blk[0] texture slots [14, 15].");
            if (map.ActorModel(map.Slices[924], 5) is not { TextureSlots: { Count: 5 } slots924 } || slots924[0] != 23 || slots924[4] != 22)
                throw new InvalidOperationException($"Boot Hill slice 924 slot 5 expected 5 blk[0] texture slots [23,24,25,26,22].");
            // Complete 14/14 SYS/SYS.BIN decoding: 128x128 8bpp overlay/sketch sheets in blocks 3..6 (0x001606A4 / 0x001606D0).
            foreach (int ovBlock in new[] { Wild3SysArchive.GrainNoiseBlock, Wild3SysArchive.ToonRampBlock, Wild3SysArchive.SketchMaskBlock, Wild3SysArchive.HalftoneSketchBlock })
            {
                byte[] ovRgba = sysArc.DecodeSystemOverlaySheetRgba(ovBlock);
                if (ovRgba.Length != Wild3SysArchive.OverlaySheetSize * Wild3SysArchive.OverlaySheetSize * 4)
                    throw new InvalidOperationException($"SYS/SYS.BIN block {ovBlock} overlay sheet length mismatch ({ovRgba.Length}).");
            }

            // Global 45-channel SCUS_972.03 0x00403390 UI shimmer animator (VRAM 8964 = SYS/SYS.BIN block 2 palette 1).
            if (executable.UiPaletteAnimChannels.Count != 45)
                throw new InvalidOperationException($"Expected 45 UI palette anim channels at 0x00403390, got {executable.UiPaletteAnimChannels.Count}.");
            var uiS0 = Wild3Map.SamplePaletteAnimChannel(executable.UiPaletteAnimChannels[0], 0);
            var uiS42 = Wild3Map.SamplePaletteAnimChannel(executable.UiPaletteAnimChannels[0], 42);
            if (uiS0 != (0, 0x00, 0x63, 0x7C) || uiS42 != (42, 0xF8, 0xF8, 0xF8))
                throw new InvalidOperationException($"UI shimmer 0x00403390 curve mismatch: f0={uiS0} f42={uiS42}.");
            byte[] uiF0 = sysArc.RenderUiSheetPaletteAnimFrame(2, 512, 1, 8, executable.UiPaletteAnimChannels, 0);
            byte[] uiF48 = sysArc.RenderUiSheetPaletteAnimFrame(2, 512, 1, 8, executable.UiPaletteAnimChannels, 42);
            if (uiF0.Length != 512 * 280 * 4 || uiF0.AsSpan().SequenceEqual(uiF48))
                throw new InvalidOperationException("SYS[2] 0x00403390 animated UI sheet frame 0 and peak frame 48 failed to diverge.");

            // Retail 4-Drifter 64x64 anime facial expression sheets (SCUS_972.03 0x00349640..0x00389640) & 20-seq timeline (0x00389640).
            Wild3DynamicTextureSlot drifterFaceTl = executable.DrifterFacialTimeline
                ?? throw new InvalidOperationException("SCUS_972.03 0x00389640 Drifter facial timeline missing.");
            if (drifterFaceTl.Sequences.Count != 20
                || Wild3Map.SampleDynamicTextureTile(drifterFaceTl, 0, 0) != 0
                || Wild3Map.SampleDynamicTextureTile(drifterFaceTl, 0, 1) != 1
                || Wild3Map.SampleDynamicTextureTile(drifterFaceTl, 0, 4) != 2
                || Wild3Map.SampleDynamicTextureTile(drifterFaceTl, 0, 7) != 1
                || Wild3Map.SampleDynamicTextureTile(drifterFaceTl, 0, 10) != 0
                || Wild3Map.SampleDynamicTextureTile(drifterFaceTl, 0, 211) != 1
                || Wild3Map.SampleDynamicTextureTile(drifterFaceTl, 5, 10) != 4
                || Wild3Map.SampleDynamicTextureTile(drifterFaceTl, 6, 10) != 10
                || Wild3Map.SampleDynamicTextureTile(drifterFaceTl, 9, 10) != 9)
                throw new InvalidOperationException("SCUS_972.03 0x00389640 Drifter facial expression timeline mismatch.");
            int decodedFaceTiles = 0;
            for (int d = 0; d < 4; d++)
            {
                byte[]? t0 = executable.DecodeDrifterFacialTile(sysArc, d, 0);
                byte[]? t2 = executable.DecodeDrifterFacialTile(sysArc, d, 2);
                byte[]? t4 = executable.DecodeDrifterFacialTile(sysArc, d, 4);
                if (t0 is not { Length: 64 * 64 * 4 } || t2 is not { Length: 64 * 64 * 4 } || t4 is not { Length: 64 * 64 * 4 }
                    || t0.AsSpan().SequenceEqual(t2) || t0.AsSpan().SequenceEqual(t4))
                    throw new InvalidOperationException($"Drifter {d} 0x00349640 facial tiles failed to diverge across blink/shout.");
                for (int t = 0; t < Wild3Executable.DrifterFacialTileCount; t++)
                {
                    if (executable.DecodeDrifterFacialTile(sysArc, d, t) is not { Length: 64 * 64 * 4 })
                        throw new InvalidOperationException($"Drifter {d} facial tile {t} failed to decode.");
                    decodedFaceTiles++;
                }
            }

            // Universal "215" collision triangles (Align16(nV) + nT*8) across all 256 STG/STGOUT.BIN tiles & key STG/STGMAP.BIN slices.
            {
                byte[] outBytes = File.ReadAllBytes(Path.Combine(root, "disc", Wild3FieldModelArchive.FieldOutFile));
                byte[] objBytes = File.ReadAllBytes(Path.Combine(root, "disc", Wild3FieldModelArchive.FieldObjFile));
                var fmArch = new Wild3FieldModelArchive(outBytes, objBytes);
                int outColTris = 0;
                for (int ti = 0; ti < fmArch.OutModels.Count; ti++)
                {
                    foreach (Wild3StageCell cell in fmArch.DecodeOutTileWalkmesh(outBytes, ti))
                        outColTris += cell.CollisionTriangles.Count;
                }
                if (outColTris != 103158)
                    throw new InvalidOperationException($"STG/STGOUT.BIN 256-tile 215 collision triangle count mismatch: got {outColTris}, expected 103158.");
                Wild3OverworldTerrainSample baskar = fmArch.SampleOverworldTerrain(outBytes, 12995f, 10965f);
                Wild3OverworldTerrainSample bootHill = fmArch.SampleOverworldTerrain(outBytes, 15718f, 564f);
                Wild3OverworldTerrainSample jollyRoger = fmArch.SampleOverworldTerrain(outBytes, 15419f, 5451f);
                Wild3OverworldTerrainSample westwood = fmArch.SampleOverworldTerrain(outBytes, 9636f, 7200f);
                Wild3OverworldTerrainSample sunsetPeak = fmArch.SampleOverworldTerrain(outBytes, 7320f, 11390f);
                Wild3OverworldTerrainSample seaOfSand = fmArch.SampleOverworldTerrain(outBytes, 4000f, 4000f);
                if (!baskar.ExactHit || baskar.Attribute != 0x0010 || baskar.Biome != 4 || !baskar.CanWalkFootOrHorse || !baskar.CanLandLombardia
                    || !bootHill.ExactHit || bootHill.Attribute != 0x0010 || bootHill.Biome != 4 || !bootHill.CanWalkFootOrHorse
                    || !jollyRoger.ExactHit || jollyRoger.Attribute != 0x001C || jollyRoger.Biome != 7 || !jollyRoger.CanWalkFootOrHorse
                    || !westwood.ExactHit || westwood.Attribute != 0x0010 || westwood.Biome != 4 || !westwood.CanWalkFootOrHorse
                    || !sunsetPeak.ExactHit || sunsetPeak.Attribute != 0x010C || sunsetPeak.Biome != 3 || !sunsetPeak.CanWalkFootOrHorse || sunsetPeak.CanLandLombardia || !sunsetPeak.CanDisembarkHorse
                    || !baskar.CanDisembarkHorse
                    || !seaOfSand.ExactHit || seaOfSand.Attribute != 0x0148 || !seaOfSand.IsSeaOfSand || seaOfSand.CanWalkFootOrHorse || !seaOfSand.CanSailSandcraft || seaOfSand.CanDisembarkSandcraft || seaOfSand.CanDisembarkHorse || seaOfSand.CanLandLombardia)
                    throw new InvalidOperationException($"Filgaia Overworld 215 biome/traversability mismatch: baskar={baskar}, bootHill={bootHill}, jollyRoger={jollyRoger}, westwood={westwood}, sunset={sunsetPeak}, sand={seaOfSand}.");
            }

            GD.Print($"MAP_CONTRACTS_OK: {map.Slices.Count} map slices ({tintedSlices} char-tinted, {objectTintedSlices} obj-tinted, {screenTintedSlices} screen-tinted, {fogSlices} fog, {yawSlices} yaw-angled, {floorSlices} floor-numbered, {blk17ValidTracks} blk17-anims, {blk18Slices} blk18-sprites, {blk19Slots} blk19-sheets, {blk20Slices} blk20-pal-anims), 44 horseback clips, 12 chest frames, 45 ui-shimmer ch, {decodedFaceTiles} drifter face tiles, the world map's {cells.Count} cells, {descriptors.Count} stage descriptors, {objects.Count} objects, {withCells} slices with cells and {withMesh} meshes read from the installed disc");
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PrintErr("MAP_CONTRACTS_FAILED: " + error.ToString());
            GetTree().Quit(1);
        }
    }
}
