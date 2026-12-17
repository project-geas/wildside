// SPDX-License-Identifier: AGPL-3.0-only
using System;
using System.IO;
using Godot;
using Wol.Engine.Install.PS2;
using Wol.Engine.Media;
using Wol.Games.Wild3.Scenes.Title;

namespace Wol.Games.Wild3.Tests;

/// <summary>
/// Checks the disc's movies: that the engine's own decoder reads the picture of the opening movie whole, that the
/// sound of the same file is read as it is written, and that the title's Opening movie item opens the player over
/// the menu. Arguments: <c>--install-root=DIR</c>, optionally <c>--capture=DIR</c> (on a display) to save a picture
/// of the movie, and optionally <c>--wait-for-the-end</c> to play the film to its end, which takes as long as the
/// film does.
/// </summary>
public partial class MovieContracts : Node
{
    private string _capture = "";
    private bool _waitForTheEnd;

    /// <summary>Waits for the given number of frames.</summary>
    private async System.Threading.Tasks.Task Frames(int count)
    {
        for (int frame = 0; frame < count; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    public override async void _Ready()
    {
        try
        {
            string root = "";
            foreach (string argument in OS.GetCmdlineUserArgs())
            {
                if (argument.StartsWith("--install-root=", StringComparison.Ordinal)) root = argument["--install-root=".Length..];
                if (argument.StartsWith("--capture=", StringComparison.Ordinal)) _capture = argument["--capture=".Length..];
                if (argument == "--wait-for-the-end") _waitForTheEnd = true;
            }
            if (root.Length == 0) throw new InvalidOperationException("pass --install-root=");
            string movie = Path.Combine(root, "disc", "BGM", "OPEN01.PSS");
            if (!File.Exists(movie)) throw new InvalidOperationException($"The installed disc does not hold {movie}.");

            // The picture: the whole movie, read by the engine's own decoder.
            var decoder = new Mpeg2VideoDecoder();
            int pictures = 0;
            using (var file = File.OpenRead(movie))
            {
                using var source = new PS2ProgramStream(file);
                while (source.TryRead(out var part))
                {
                    if (part.IsPicture) decoder.Feed(part.Data, 0, part.Data.Length);
                    while (decoder.TryDecodeFrame(out var frame))
                    {
                        if (frame == null) break;
                        if (frame.Width != 640 || frame.Height != 448) throw new InvalidOperationException($"The movie's picture is {frame.Width} by {frame.Height}, not 640 by 448.");
                        pictures++;
                    }
                }
                decoder.Finish();
                while (decoder.TryDecodeFrame(out var frame))
                {
                    if (frame == null) break;
                    if (frame.Width != 640 || frame.Height != 448) throw new InvalidOperationException($"The movie's picture is {frame.Width} by {frame.Height}, not 640 by 448.");
                    pictures++;
                }
            }
            if (pictures != 3060) throw new InvalidOperationException($"The opening movie holds {pictures} pictures, not 3060.");
            if (decoder.PicturesDecoded != 3060) throw new InvalidOperationException($"The engine decoded {decoder.PicturesDecoded} pictures, not 3060.");
            if (Math.Abs(decoder.FrameRate - 30) > 0.001) throw new InvalidOperationException($"The movie runs at {decoder.FrameRate} pictures a second, not 30.");

            // The sound: the track the same file carries, read as it is written.
            PS2MovieAudio sound;
            using (var file = File.OpenRead(movie)) sound = PS2MovieAudio.Decode(file);
            if (sound.SampleRate != 48000) throw new InvalidOperationException($"The movie's sound runs at {sound.SampleRate} Hz, not 48000.");
            if (sound.Channels != 2) throw new InvalidOperationException($"The movie's sound has {sound.Channels} channels, not 2.");
            if (sound.Seconds < 101.5 || sound.Seconds > 102.5) throw new InvalidOperationException($"The movie's sound lasts {sound.Seconds:F2} s, not about 102.");
            if (sound.Pcm.Length % (2 * sound.Channels) != 0) throw new InvalidOperationException("The movie's sound does not hold a whole number of samples.");
            if (sound.Pcm.Length != (int)(sound.Seconds * sound.SampleRate) * sound.Channels * 2)
                throw new InvalidOperationException("The movie's sound does not hold the samples its own length names.");

            // The title: switching on plays the opening movie, as the retail boot does.
            GetNode<Runtime.RetailContent>("/root/RetailContent").BootMoviePending = true;
            var screen = GD.Load<PackedScene>("res://scenes/title/title.tscn").Instantiate<TitleSequence>();
            AddChild(screen);
            await Frames(3);
            if (screen.Movie is null) throw new InvalidOperationException("Switching on does not open the opening movie.");
            await Frames(10);
            if (screen.Movie!.PicturesShown < 1) throw new InvalidOperationException("The movie shows no picture.");
            if (screen.Movie.PictureSize != new Vector2I(640, 448)) throw new InvalidOperationException($"The movie's picture on screen is {screen.Movie.PictureSize}, not 640 by 448.");
            // let the movie play a little, so that the picture on the screen is of the film and not of its start
            double until = Time.GetTicksMsec() / 1000.0 + 6.0;
            while (Time.GetTicksMsec() / 1000.0 < until) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            // the picture on the screen is of the film: it holds light, and it fills the console's 4:3 frame
            if (screen.Movie.Picture is not { } image) throw new InvalidOperationException("The movie holds no picture on the screen.");
            int light = 0;
            for (int row = 0; row < image.GetHeight(); row += 8)
                for (int column = 0; column < image.GetWidth(); column += 8)
                {
                    Color colour = image.GetPixel(column, row);
                    if (Math.Max(colour.R, Math.Max(colour.G, colour.B)) > 0.4f) light++;
                }
            if (light == 0) throw new InvalidOperationException("The picture on the screen is black.");
            Rect2 rect = screen.Movie.PictureRect;
            if (rect.Size.X <= 0 || rect.Size.Y <= 0) throw new InvalidOperationException("The picture on the screen has no place.");
            if (Math.Abs(rect.Size.X / rect.Size.Y - 4f / 3f) > 0.01f)
                throw new InvalidOperationException($"The picture on the screen is {rect.Size}, not in the console's 4:3 frame.");

            if (_capture.Length != 0)
            {
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                Directory.CreateDirectory(_capture);
                SaveScreen(Path.Combine(_capture, "movie.png"));
                image.SavePng(Path.Combine(_capture, "movie_picture.png"));
            }

            // The film to its end: the title takes the player back and the menu is there again.
            if (_waitForTheEnd)
            {
                double giveUp = Time.GetTicksMsec() / 1000.0 + 130.0;
                while (screen.Movie is { } playing && !playing.Finished && Time.GetTicksMsec() / 1000.0 < giveUp)
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (screen.Movie is { } unfinished && !unfinished.Finished)
                    throw new InvalidOperationException("The movie did not play to its end.");
                await Frames(3);
                if (screen.Movie is not null) throw new InvalidOperationException("The title keeps the player after the film is over.");
                if (screen.Labels.Count == 0) throw new InvalidOperationException("The title has no menu after the film.");
            }

            screen.StopActiveMovie();
            await Frames(2);
            screen.QueueFree();
            await Frames(2);
            GD.Print("MOVIE_CONTRACTS_OK: the opening movie's 3060 pictures and its sound are read by the engine, and the title plays it");
            GetTree().Quit(0);
        }
        catch (Exception error)
        {
            GD.PrintErr("MOVIE_CONTRACTS_FAILED: " + error.ToString());
            GetTree().Quit(1);
        }
    }

    /// <summary>
    /// Saves the screen as the display shows it. With the engine's HDR on, the screen is kept in linear light and the
    /// display encodes it to sRGB; the saved picture is encoded the same way, so it can be set beside a retail capture.
    /// </summary>
    private void SaveScreen(string path)
    {
        Image screen = GetViewport().GetTexture().GetImage();
        if (GetViewport().UseHdr2D)
        {
            screen.Convert(Image.Format.Rgbaf);
            byte[] data = screen.GetData();
            var encoded = new byte[data.Length / 4];
            for (int i = 0; i < encoded.Length; i++)
            {
                float v = Math.Clamp(BitConverter.ToSingle(data, i * 4), 0f, 1f);
                if (i % 4 != 3) v = v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1f / 2.4f) - 0.055f;
                encoded[i] = (byte)Math.Round(v * 255f);
            }
            screen = Image.CreateFromData(screen.GetWidth(), screen.GetHeight(), false, Image.Format.Rgba8, encoded);
        }
        screen.SavePng(path);
    }
}
