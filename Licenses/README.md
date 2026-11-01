# Bundled components

- Avalonia 11.3.22 (PulsarConfig): [MIT license](Avalonia.txt).
- DM Sans and Manrope fonts: [DM Sans license](DM-Sans.txt), [Manrope license](Manrope.txt).
- MicroCom.Runtime: [MIT license](MicroCom.txt).
- SkiaSharp: [license](SkiaSharp.txt) and [third-party notices](SkiaSharp-NOTICES.txt).
- HarfBuzzSharp: [license and notices](HarfBuzzSharp.txt).
- Terminal.Gui 1.19.0 (MagnetarConfig): [license](Terminal.Gui.txt), copied from its v1.19.0 source.
- NStack.Core 1.1.1: [notices](NStack.txt), copied from the source commit recorded
  in the NuGet package: `ce985f39994ac88fe410c3ef776a96ced04764cd`.
- SharpCompress 0.50.4 (MagnetarConfig only): [license](SharpCompress.txt),
  bundled to read upstream server `.7z` packages without an external extractor.
- .NET runtime, System.Management, and System.CodeDom: Microsoft/.NET Foundation
  components. Releases include the redistributed runtime package's `LICENSE.TXT`
  and `THIRD-PARTY-NOTICES.TXT`, named by platform.

Distribute these notices and the repository license with release executables.

Steam integration follows Pulsar PR #78 and Valve's compatibility-tool manifest
format. No code from its GPL-derived experimental shell installer is redistributed;
downloads, verification, launch routing and registration are implemented in C#.
