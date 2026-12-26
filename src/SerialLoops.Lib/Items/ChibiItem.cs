using System.Collections.Generic;
using System.IO;
using System.Linq;
using HaruhiChokuretsuLib.Archive;
using HaruhiChokuretsuLib.Archive.Data;
using HaruhiChokuretsuLib.Archive.Graphics;
using HaruhiChokuretsuLib.Util;
using SerialLoops.Lib.Util;
using SkiaSharp;

namespace SerialLoops.Lib.Items;

public class ChibiItem : Item, IPreviewableGraphic
{
    public Chibi Chibi { get; set; }
    public int TopScreenIndex { get; set; }
    public int ChibiIndex { get; set; }
    public List<(string Name, ChibiGraphics Chibi)> ChibiEntries { get; set; } = new();
    public Dictionary<string, bool> ChibiEntryModifications { get; set; } = new();
    public Dictionary<string, List<(SKBitmap Frame, short Timing)>> ChibiAnimations { get; set; } = new();

    public ChibiItem(Chibi chibi, int chibiIndex, Project project) : base($"CHIBI{chibi.ChibiEntries[0].Animation}",
        ItemType.Chibi)
    {
        List<string> chibiIndices = ["", "KYN", "HAL", "MIK", "NAG", "KOI"];

        Chibi = chibi;
        ChibiIndex = chibiIndex + 1;
        string firstAnimationName = project.Grp.GetFileByIndex(Chibi.ChibiEntries[0].Animation).Name;
        Name = $"CHIBI_{firstAnimationName[..firstAnimationName.IndexOf('_')]}";
        DisplayName = $"CHIBI_{firstAnimationName[..firstAnimationName.IndexOf('_')]}";
        TopScreenIndex = chibiIndices.IndexOf(firstAnimationName[..3]);
        ChibiEntries.AddRange(Chibi.ChibiEntries.Where(c => c.Animation > 0)
            .Select(c => (project.Grp.GetFileByIndex(c.Animation).Name[..^3], new ChibiGraphics(c, project))));
        ChibiEntries.ForEach(e => ChibiEntryModifications.Add(e.Name, false));
        ChibiEntries.ForEach(e => ChibiAnimations.Add(e.Name, GetChibiAnimation(e.Name, project.Grp)));
    }

    public void SetChibiAnimation(string entryName, List<(SKBitmap, short)> framesAndTimings, ILogger log)
    {
        ChibiGraphics chibiGraphics = ChibiEntries.First(c => c.Name == entryName).Chibi;
        ChibiEntryModifications[entryName] = true;
        PnnQuantizer quantizer = new();
        List<SKColor> palette = quantizer.GetPaletteFromImages([.. framesAndTimings.Select(f => f.Item1)], 256, log, true);
        List<SKColor> exact = [.. framesAndTimings.SelectMany(f => f.Item1.Pixels).Where(c => c.Alpha > 0).Distinct()];
        if (exact.Count < 256)
            palette = exact;
        else
            palette.RemoveAll(c => c.Alpha == 0);
        palette.Insert(0, SKColors.Transparent);
        GraphicsFile texture =
            chibiGraphics.Animation.SetFrameAnimationAndGetTexture(framesAndTimings, palette);
        if (texture is null)
        {
            log.LogError("Failed to replace chibi animation: please ensure your frames are all the same size.");
            return;
        }
        texture.Determinant = chibiGraphics.Texture.Determinant;
        texture.Index = chibiGraphics.Texture.Index;
        texture.Unknown08 = chibiGraphics.Texture.Unknown08;
        texture.RenderWidth = (short)(framesAndTimings[0].Item1.Width * chibiGraphics.Animation.AnimationEntries
            .DistinctBy(a => ((FrameAnimationEntry)a).FrameOffset).Count());
        texture.RenderHeight = (short)framesAndTimings[0].Item1.Height;
        chibiGraphics.Texture = texture;
        ChibiAnimations[entryName] = GetChibiAnimation(entryName, null);
        UnsavedChanges = true;
    }

    public List<(SKBitmap Frame, short Timing)> GetChibiAnimation(string entryName, ArchiveFile<GraphicsFile> grp)
    {
        ChibiGraphics chibiGraphics = ChibiEntries.First(c => c.Name == entryName).Chibi;
        GraphicsFile animation = chibiGraphics.Animation;

        IEnumerable<SKBitmap> frames = animation.GetAnimationFrames(chibiGraphics.Texture).Select(f => f.GetImage());
        IEnumerable<short> timings = animation.AnimationEntries.Select(a => ((FrameAnimationEntry)a).Time);

        return frames.Zip(timings).ToList();
    }

    public override void Refresh(Project project, ILogger log)
    {
        ChibiAnimations.Clear();
        ChibiEntries.ForEach(e => ChibiAnimations.Add(e.Name, GetChibiAnimation(e.Name, project.Grp)));
    }

    SKBitmap IPreviewableGraphic.GetPreview(Project project)
    {
        return ChibiAnimations.First().Value.First().Frame;
    }

    public enum Direction
    {
        DOWN_LEFT = 0,
        DOWN_RIGHT = 1,
        UP_LEFT = 2,
        UP_RIGHT = 3
    }

    public static string DirectionToCode(Direction direction)
    {
        return direction switch
        {
            Direction.DOWN_LEFT => "_BL",
            Direction.DOWN_RIGHT => "_BR",
            Direction.UP_LEFT => "_UL",
            _ => "_UR",
        };
    }

    public class ChibiGraphics(ChibiEntry entry, Project project)
    {
        public GraphicsFile Texture { get; set; } = project.Grp.GetFileByIndex(entry.Texture);
        public GraphicsFile Animation { get; set; } = project.Grp.GetFileByIndex(entry.Animation);

        public void Write(Project project, ILogger log)
        {
            using MemoryStream textureStream = new();
            Texture.GetImage().Encode(textureStream, SKEncodedImageFormat.Png, 1);
            IO.WriteBinaryFile(Path.Combine("assets", "graphics", $"{Texture.Index:X3}.png"), textureStream.ToArray(),
                project, log);
            IO.WriteStringFile(Path.Combine("assets", "graphics", $"{Texture.Index:X3}.gi"),
                Texture.GetGraphicInfoFile(), project, log);

            IO.WriteBinaryFile(Path.Combine("assets", "graphics", $"{Animation.Index:X3}.bna"), Animation.GetBytes(),
                project, log);
        }
    }

    public override string ToString() => DisplayName;
}
