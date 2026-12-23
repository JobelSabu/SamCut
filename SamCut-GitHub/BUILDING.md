# Building SamCut

## Compile the Windows programs

On Windows with .NET Framework 4.x installed, open PowerShell in the repository folder and run

```powershell
.\scripts\Build.ps1
```

The script uses the Windows .NET Framework C# compiler and writes `SamCut.exe`, `Setup.exe`, and `Setup.exe.config` to `build`. The logo is embedded in the application and the icon is embedded in both executables.

## Run the portable app

Place `build\SamCut.exe` next to a `Runtime` directory. The runtime must contain `python_embeded\python.exe`, `ComfyUI\main.py`, and the compatible SAM3 checkpoint in `ComfyUI\models\checkpoints`. The workflow expects the SAM3 nodes supported by the bundled ComfyUI version. Open `SamCut.exe` from that folder.

## Prepare an installer

The installer expects a ZIP64 archive named `payload.zip` beside `Setup.exe`. Its root must contain `SamCut.exe`, `README.txt`, and the complete `Runtime` directory. Preserve all relative paths. The installer checks for `Runtime\ComfyUI\models\checkpoints\sam3.1_multiplex_fp16.safetensors`.

Create the archive only from components you are permitted to redistribute. Keep it out of Git. The installer installs for the current Windows user and creates desktop and Start menu shortcuts. It can update an earlier SAM3 Video Desktop installation while keeping its results.

## Sharing

Publish source and documentation in the repository. Host any permitted large binary bundle separately and add its download link to the README. GitHub has individual file size limits for repositories and releases.
