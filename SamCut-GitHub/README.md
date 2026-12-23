# SamCut

![SamCut logo](assets/SamCutLogo.png)

SamCut is a Windows desktop interface for text-guided video segmentation with SAM3. Choose a video, describe the subject, and preview the segmented output.

## Features

- Input and output preview panels with playback and seeking
- Subject prompt and segmentation controls
- Adjustable threshold, refinement passes, and preview frame rate
- Local processing through a bundled ComfyUI runtime
- Portable application and optional Windows installer

## Requirements

- 64-bit Windows 10 or 11 and .NET Framework 4.8
- NVIDIA GPU and a compatible driver for the bundled CUDA runtime
- A compatible ComfyUI portable runtime and SAM3 checkpoint
- Sufficient disk space for the runtime, model, and results

## Using the app

Keep `SamCut.exe` beside the `Runtime` folder. Launch SamCut, upload a video, enter a subject such as `person`, and select **Segment video**. Results are saved in the configured results folder as animated WebP files. Preview loops cover up to the first 12 seconds.

The source repository excludes the runtime, model weights, and installer payload. These are needed to run the segmentation workflow. See [BUILDING.md](BUILDING.md) for build and folder instructions.

## Project layout

- `src/app` contains the Windows desktop application.
- `src/installer` contains the Windows installer.
- `assets` contains the SamCut logo and Windows icon.
- `scripts` contains the build script and installer configuration.

## Third-party components

ComfyUI, SAM3, and their dependencies have their own licenses. Review the applicable terms before distributing a bundled runtime or model checkpoint. This repository does not include model weights or third-party runtimes.

## Contributing

Issues and pull requests are welcome. Include steps to reproduce a problem and relevant details about your Windows and GPU environment. Avoid attaching private videos or logs containing personal information.

## License

An open-source license has not yet been selected for SamCut. The project owner should add a `LICENSE` file after confirming the rights to the code and assets.
