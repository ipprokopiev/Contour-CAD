# Release checklist

Build on Windows x64 in a clean directory as described in [Build.txt](Build.txt). Use a new three-part numeric version in Contour.csproj, UI labels, file headers and documentation. Run the full tests and review the package contents. Keep private designs, local paths and credentials out of the publish folder.

From the repository root, package a clean publish folder containing the runtime and bundled examples. Use a separate output directory that already exists.

```powershell
python package_release.py publish ..\artifacts
```

Build the per-user offline setup with PowerShell 7 and Inno Setup 6.7.3. Give the build script a fresh directory outside the checkout. The installer uses a self-contained win-x64 publish and includes the same clean Python runtime as the portable ZIP. Check the version of .NET in the build script before each release.

```powershell
./installer/Build-Setup.ps1 -Compiler 'C:\Tools\Inno\ISCC.exe' -Runtime publish/runtime -Artifacts ../artifacts -BuildDirectory ../payload
$setup = (Get-Item ../artifacts/Contour-CAD-X.Y.Z-Setup-x64.exe).FullName
./installer/Sign-Setup.ps1 -Setup $setup
$env:CONTOUR_TEST_SETUP = $setup
dotnet publish/Contour.dll --test --updates
```

The signing key lives in the Windows CNG key store of the original release account under `ContourCAD-Release-1`. Retain that profile and a protected key backup. Only the public key belongs in Git. Initialization is for a new trust chain. Changing the key without a transition release prevents installed copies from trusting new installers. Sign the final executable after any Authenticode step. The detached signature is ECDSA P-256 with SHA-256, 64-byte P1363 format, over the UTF-8 setup filename, LF, and lowercase SHA-256 hex digest.

For isolated setup testing, pass `/ISOLATED=1 /VERYSILENT /NORESTART /DIR="C:\path\to\temporary-folder"`. This skips registration and shortcuts. Repeat with `/UPDATE=1` for an upgrade, then run the test installation's uninstaller.

Publish the tested commit on main. Create a GitHub release tagged `vX.Y.Z` at that commit. Upload the installer, its `.exe.sig` and `.exe.sha256` files. Also attach `Contour-CAD-X.Y.Z-win-x64.zip` and its `.sha256` file before marking the release as latest. Retain the single root directory `Contour-X.Y.Z/` in the archive. Keep archives below 512 MiB compressed, 2 GiB unpacked and 20,000 entries. The updater reads the digest directly from the [GitHub Releases API](https://docs.github.com/en/rest/releases/releases#get-the-latest-release).

Run the public download test from a writable scratch directory with the path to the just-built DLL.

```powershell
dotnet publish/Contour.dll --test --live-update
```

Check the generated report.txt and release.txt. The test downloads and expands the ZIP, then downloads and verifies the installer without running it. Run the full test suite from that copy and verify the UI. For the next release, also check the Updates dialog from the previous build.
