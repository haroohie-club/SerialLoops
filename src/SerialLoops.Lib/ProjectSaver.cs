using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using HaruhiChokuretsuLib.Archive;
using HaruhiChokuretsuLib.Archive.Data;
using HaruhiChokuretsuLib.Archive.Event;
using HaruhiChokuretsuLib.Archive.Graphics;
using HaruhiChokuretsuLib.Util;
using SerialLoops.Lib.Items;
using SerialLoops.Lib.SaveFile;
using SerialLoops.Lib.Util;
using SkiaSharp;

namespace SerialLoops.Lib;

public class ProjectSaver(Project project, ILogger log)
{
    public Dictionary<string, IncludeEntry[]> GetIncludes()
    {
        return new()
        {
            {
                "GRPBIN", project.Grp.GetSourceInclude().Split('\n').Where(s => !string.IsNullOrEmpty(s))
                    .Select(i => new IncludeEntry(i)).ToArray()
            },
            {
                "DATBIN", project.Dat.GetSourceInclude().Split('\n').Where(s => !string.IsNullOrEmpty(s))
                    .Select(i => new IncludeEntry(i)).ToArray()
            },
            {
                "EVTBIN", project.Evt.GetSourceInclude().Split('\n').Where(s => !string.IsNullOrEmpty(s))
                    .Select(i => new IncludeEntry(i)).ToArray()
            },
        };
    }

    public void SaveChrData()
    {
        if (project is null)
            return;

        IO.WriteStringFile(Path.Combine("assets", "data", $"{project.ChrData.Index:X3}.s"),
            project.ChrData.GetSource(new()
            {
                {
                    "GRPBIN", [
                        .. project.Grp.GetSourceInclude().Split('\n').Where(l => !string.IsNullOrWhiteSpace(l))
                            .Select(l => new IncludeEntry(l)),
                    ]
                }
            }), project, log);
    }

    public void SaveExtra()
    {
        if (project is null)
            return;

        IO.WriteStringFile(Path.Combine("assets", "data", $"{project.Extra.Index:X3}.s"),
            project.Extra.GetSource([]), project, log);
    }

    public void SaveMessInfo()
    {
        if (project is null)
            return;

        IO.WriteStringFile(Path.Combine("assets", "data", $"{project.MessInfo.Index:X3}.s"),
            project.MessInfo.GetSource([]), project, log);
    }

    public void SaveScenario()
    {
        IO.WriteStringFile(
            Path.Combine("assets", "events", $"{project.Evt.GetFileByName("SCENARIOS").Index:X3}.s"),
            project.Scenario.GetSource(GetIncludes(), log), project, log);
    }

    public void SaveBackgroundItem(BackgroundItem item)
    {
        if (project is null)
            return;

        SaveExtra();

        item.Write(project, log);
        item.UnsavedChanges = false;
    }

    public void SaveBackgroundMusicItem(BackgroundMusicItem item)
    {
        if (project is null)
            return;

        SaveExtra();
        item.UnsavedChanges = false;
    }

    public void SaveCharacterItem(CharacterItem item)
    {
        if (project is null)
            return;

        if (item.NameplateProperties.Name != item.DisplayName[4..] || item.NameplateOverride is not null)
        {
            using SKCanvas nameplateCanvas = new(project.NameplateBitmap);
            using SKCanvas speakerCanvas = new(project.SpeakerBitmap);
            SKBitmap blankNameplate = SKBitmap.Decode("Resources/BlankNameplate.png");
            SKBitmap blankNameplateBaseArrow = SKBitmap.Decode("Resources/BlankNameplateBaseArrow.png");

            item.Rename($"CHR_{item.NameplateProperties.Name}", project);
            if (item.NameplateOverride is not null)
            {
                nameplateCanvas.DrawRect(new(0, 16 * ((int)item.MessageInfo.Character - 1), 64,
                    16 * (int)item.MessageInfo.Character), new() { Color = new(0, 128, 0) });
                project.SpeakerBitmap.Erase(SKColors.Transparent, new(0, 16 * ((int)item.MessageInfo.Character - 1), 64,
                    16 * (int)item.MessageInfo.Character));
                nameplateCanvas.DrawBitmap(
                    item.NameplateOverride,
                    new SKRect(0, 16 * ((int)item.MessageInfo.Character - 1), 64,
                        16 * (int)item.MessageInfo.Character), SKSamplingOptions.Default);
                speakerCanvas.DrawBitmap(
                    item.NameplateOverride,
                    new SKRect(0, 16 * ((int)item.MessageInfo.Character - 1), 64,
                        16 * (int)item.MessageInfo.Character), SKSamplingOptions.Default);
            }
            else
            {
                nameplateCanvas.DrawBitmap(
                    item.GetNewNameplate(blankNameplate, blankNameplateBaseArrow, project),
                    new SKRect(0, 16 * ((int)item.MessageInfo.Character - 1), 64,
                        16 * (int)item.MessageInfo.Character), SKSamplingOptions.Default);
                speakerCanvas.DrawBitmap(
                    item.GetNewNameplate(blankNameplate, blankNameplateBaseArrow, project,
                        transparent: true),
                    new SKRect(0, 16 * ((int)item.MessageInfo.Character - 1), 64,
                        16 * (int)item.MessageInfo.Character), SKSamplingOptions.Default);
            }

            SaveNameplates(nameplateCanvas, speakerCanvas);
        }

        SaveMessInfo();
        item.UnsavedChanges = false;
    }

    public void SaveCharacterSpriteItem(CharacterSpriteItem item)
    {
        SaveChrData();

        item.Graphics.Write(project, log);
        item.UnsavedChanges = false;
    }

    public void SaveChessPuzzleItem(ChessPuzzleItem item)
    {
        IO.WriteStringFile(Path.Combine("assets", "data", $"{item.ChessPuzzle.Index:X3}.s"),
            item.ChessPuzzle.GetSource([]), project, log);
        item.UnsavedChanges = false;
    }

    public void SaveChibiItem(ChibiItem item)
    {
        foreach (string chibiEntry in item.ChibiEntryModifications.Keys)
        {
            if (item.ChibiEntryModifications[chibiEntry])
            {
                item.ChibiEntries.FirstOrDefault(c => c.Name == chibiEntry).Chibi
                    ?.Write(project, log);
            }
        }
        item.UnsavedChanges = false;
    }

    public void SaveGroupSelectionItem(GroupSelectionItem item)
    {
        project.Scenario.Selects[item.Index] = item.Selection;
        SaveScenario();
        item.UnsavedChanges = false;
    }

    public void SavePlaceItem(PlaceItem item)
    {
        if (item.PlaceName != item.DisplayName[4..])
        {
            item.Rename($"PLC_{item.PlaceName}", project);
        }

        MemoryStream placeStream = new();
        SKTypeface msGothicHaruhi = SKTypeface.FromFile("Resources/MS-Gothic-Haruhi.ttf");
        SKBitmap newPlaceImage =
            PlaceItem.Unscramble(PlaceItem.Unscramble(item.GetNewPlaceGraphic(msGothicHaruhi)));
        item.PlaceGraphic.SetImage(newPlaceImage);
        newPlaceImage.Encode(placeStream, SKEncodedImageFormat.Png, 1);
        IO.WriteBinaryFile(Path.Combine("assets", "graphics", $"{item.PlaceGraphic.Index:X3}.png"),
            placeStream.ToArray(), project, log);
        IO.WriteStringFile(Path.Combine("assets", "graphics", $"{item.PlaceGraphic.Index:X3}.gi"),
            item.PlaceGraphic.GetGraphicInfoFile(), project, log);
        item.UnsavedChanges = false;
    }

    public void SaveItemItem(ItemItem item)
    {
        item.Write(project, log);
        item.UnsavedChanges = false;
    }

    public void SaveLayoutItem(LayoutItem item)
    {
        GraphicsFile layout = item.Layout;
        IO.WriteStringFile(Path.Combine("assets", "graphics", $"{layout.Index:X3}.lay"),
            JsonSerializer.Serialize(layout.LayoutEntries, Project.SERIALIZER_OPTIONS), project, log);
        item.UnsavedChanges = false;
    }

    public void SavePuzzleItem(PuzzleItem item)
    {
        PuzzleFile puzzle = item.Puzzle;
        IO.WriteStringFile(Path.Combine("assets", "data", $"{puzzle.Index:X3}.s"), puzzle.GetSource(GetIncludes()),
            project, log);
        item.UnsavedChanges = false;
    }

    public void SaveScenarioItem(ScenarioItem item)
    {
        ScenarioStruct scenario = item.Scenario;
        project.Scenario.Commands = scenario.Commands;
        SaveScenario();
        item.UnsavedChanges = false;
    }

    public void SaveScriptItem(ScriptItem item)
    {
        Dictionary<string, IncludeEntry[]> includes = GetIncludes();
        project.RecalculateEventTable();
        IO.WriteStringFile(Path.Combine("assets", "events", $"{project.EventTableFile.Index:X3}.s"), project.EventTableFile.GetSource(includes), project, log);
        EventFile evt = item.Event;
        evt.CollectGarbage();
        IO.WriteStringFile(Path.Combine("assets", "events", $"{evt.Index:X3}.s"), evt.GetSource(includes), project, log);
        item.UnsavedChanges = false;
    }

    public void SaveSystemTextureItem(SystemTextureItem item)
    {
        item.Write(project, log);
        item.UnsavedChanges = false;
    }

    public void SaveTopicItem(TopicItem item)
    {
        IO.WriteStringFile(Path.Combine("assets", "events", $"{project.TopicFile.Index:X3}.s"),
            project.TopicFile.GetSource([]), project, log);
        item.UnsavedChanges = false;
    }

    public void SaveVoicedLineItem(VoicedLineItem item)
    {
        if (project.VoiceMap is not null)
        {
            IO.WriteStringFile(Path.Combine("assets", "events", $"{project.VoiceMap.Index:X3}.s"),
                project.VoiceMap.GetSource(), project, log);
            item.UnsavedChanges = false;
        }
    }

    public void SaveSaveItem(SaveItem item)
    {
        File.WriteAllBytes(item.SaveLoc, item.Save.GetBytes());
        item.UnsavedChanges = false;
    }

    public void SaveNameplates(SKCanvas nameplateCanvas, SKCanvas speakerCanvas)
    {
        nameplateCanvas.Flush();
        speakerCanvas.Flush();
        MemoryStream nameplateStream = new();
        project.NameplateBitmap.Encode(nameplateStream, SKEncodedImageFormat.Png, 1);
        IO.WriteBinaryFile(Path.Combine("assets", "graphics", "B87.png"), nameplateStream.ToArray(),
            project, log);
        IO.WriteStringFile(Path.Combine("assets", "graphics", "B87.gi"),
            JsonSerializer.Serialize(project.NameplateInfo),
            project, log);
    }
}
