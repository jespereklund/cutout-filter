# Cutout

Cutout is a Windows app that turns images into solid shapes with sharp edges, like pieces of colored paper. Adobe Photoshop’s Cutout filter inspired the effect. Cutout uses its own algorithm, so the results may differ from Photoshop’s.

The app was built through **vibe coding with ChatGPT**. A conversation about how the filter should look and how the app should work shaped its features.

## Getting started

1. Run `Cutout.exe`. If you downloaded the source code, [build the app](#building-the-app) first.
2. Choose an image in the opening dialog or drop a JPG, PNG, BMP, or TIFF file into the window.
3. Adjust the sliders and watch the preview. Hold the spacebar to see the original.
4. Click **Apply filter**. You can keep adjusting the settings in the main window.
5. Click **Save as PNG** (`Ctrl+S`) to save the result at the original resolution. The color view preserves transparency.

| Setting | Range | Effect |
| --- | --- | --- |
| Number of levels | 2–20 | Sets the maximum number of colors in the filtered image. |
| Edge simplicity | 0–10 | Higher values merge small details into larger shapes. |
| Edge fidelity | 1–3 | Higher values preserve more detail along edges. |

Both **Edge simplicity** and **Edge fidelity** support continuous adjustment. Use the arrow keys to change either value in steps of 0.01.

The palette starts collapsed. Click **Colors used** to expand or collapse it. Each entry shows a swatch, the exact hex code, and a CSS color name. The ≈ symbol marks the closest available name. Click a hex code to copy it to the clipboard, including the leading `#`, for example `#FF0000`.

## Contour

Select **Contour** to draw white lines (`#FFFFFF`) between regions on a black background. Transparent areas also appear black. Lines are three pixels wide at the original image resolution.

Clear **Contour** to edit colors. Switching views preserves the palette and the **Grayscale** setting.

## Numbers

Select **Numbers** to add a small number to each connected region. Open **Colors used** to find the matching numbers. In **Contour** mode, the palette shows the colors behind the outlines. The saved PNG includes the numbers. Numbers may overlap in very small regions.

## Changing colors

Click **Randomize colors** to try a new palette. The shapes stay the same, and regions that share a color receive the same new color. Click again to try another palette. In grayscale mode, the button reads **Randomize shades of gray**. Clear **Contour** to use this button.

Select **Grayscale** to display both automatic and custom colors in shades of gray. Click a swatch to adjust its shade from black (0) to white (255), then click **OK**. PNG and JSON exports use the displayed palette.

Clear **Grayscale** to return to color. Cutout remembers your gray levels for the current palette. If you change a color in color mode, Cutout recalculates the corresponding shade of gray.

To change a color, click a swatch under **Colors used**, choose a new color in the Windows color picker, and click **OK**. All regions with that color change together in the preview and in PNG and JSON exports. Identical colors appear as a single entry.

You can adjust **Edge simplicity** and **Edge fidelity** while keeping your custom colors. Cutout generates a new palette when you change **Number of levels**, click **Reset settings**, or open another image.

## Exporting colors as JSON

Click **Export colors as JSON…** below the palette and choose where to save the file. The suggested file name uses the image name followed by `-colors.json`. The `number` field gives each color’s position in the displayed palette, starting at 1. It matches the labels shown when **Numbers** is on and is included even when labels are hidden. The `exactMatch` field indicates whether the CSS name matches the color exactly.

```json
[
  {"number":1,"hex":"#FF0000","rgb":{"r":255,"g":0,"b":0},"cssName":"Red","exactMatch":true},
  {"number":2,"hex":"#0000FE","rgb":{"r":0,"g":0,"b":254},"cssName":"Blue","exactMatch":false}
]
```

## Large images and errors

Cutout checks image dimensions before loading the full image. The limits are 64 million pixels in total and 32,767 pixels on either side. An 8,000 × 8,000 image is exactly at the total pixel limit. Even a small JPEG file can require a lot of memory when opened.

If the image is too large or memory runs low, open a lower-resolution copy. Cutout leaves the original at its full size.

For PNG and JSON exports, Cutout first writes a temporary file in the selected folder. It replaces an existing file only after the write succeeds.

## Building the app

You need 64-bit Windows, Windows PowerShell, and .NET Framework 4.x with WPF and the C# compiler `csc.exe`. The build script uses the compiler in `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319`. No external packages are required.

Close any running copy of Cutout so Windows can overwrite the executable. Open PowerShell in the project folder containing `build.ps1` and run the following command.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

`Bypass` applies only to the PowerShell process running the build script. The script compiles the C# files and embeds the interface from `Main.xaml` in `Cutout.exe`. The executable appears in the project folder. Git ignores it through `.gitignore`.

Run the app from the same folder.

```powershell
.\Cutout.exe
```

## Automated tests

Run the built-in tests from PowerShell. An exit code of `0` means all tests passed.

```powershell
.\Cutout.exe --test | Out-Null
$LASTEXITCODE
```

## Source code

| File | Contents |
| --- | --- |
| `App.cs` | Windows, user interactions, image files, palette, and tests |
| `Filter.cs` | Color selection, shape simplification, and edge processing |
| `Main.xaml` | WPF interface layout and styling |
| `build.ps1` | PowerShell build script |
