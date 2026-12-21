using System.Runtime.InteropServices;
using Raylib_cs;
using SkiaGameRendering;
using SkiaSharp;
using Tests.Shared;
using Xunit;
using RaylibApi = Raylib_cs.Raylib;

namespace Tests.Raylib.OGL;

/// <summary>
/// <c>EndWithoutDrawing()</c> must leave the back buffer alone; only <c>End()</c> composites the texture.
/// </summary>
[Collection(RaylibWindowCollection.Name)]
public sealed class RaylibEndWithoutDrawingTests
{
    [NotMacOsFact]
    public unsafe void EndWithoutDrawing_LeavesBackBufferUntouched()
    {
        VendoredOpenGl.PreloadIfPresent();
        RaylibApi.SetConfigFlags(ConfigFlags.HiddenWindow);
        RaylibApi.InitWindow(64, 64, "Tests.Raylib.OGL");
        try
        {
            SkiaRenderer.Initialize();
            try
            {
                using var canvas = new SkiaRenderTarget2D(64, 64);
                var bg = new Color(100, 149, 237, 255);

                RaylibApi.BeginDrawing();
                RaylibApi.ClearBackground(bg);
                canvas.Begin();
                canvas.Canvas.Clear(SKColors.Red);
                canvas.EndWithoutDrawing();

                Rlgl.DrawRenderBatchActive();
                var image = RaylibApi.LoadImageFromScreen();
                RaylibApi.EndDrawing();
                try
                {
                    var rgba = new byte[image.Width * image.Height * 4];
                    Marshal.Copy((IntPtr)image.Data, rgba, 0, rgba.Length);
                    var i = (32 * image.Width + 32) * 4;
                    Assert.Equal((bg.R, bg.G, bg.B), (rgba[i], rgba[i + 1], rgba[i + 2]));
                }
                finally
                {
                    RaylibApi.UnloadImage(image);
                }
            }
            finally
            {
                SkiaRenderer.Dispose();
            }
        }
        finally
        {
            RaylibApi.CloseWindow();
        }
    }
}
