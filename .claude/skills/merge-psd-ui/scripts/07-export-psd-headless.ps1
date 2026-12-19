# PowerShell — export layers + layers.csv of ONE artboard from the PSD open in Photoshop, WITHOUT clicking dialogs.
# Fill the 4 variables at the top, then run: powershell -ExecutionPolicy Bypass -File 07-export-psd-headless.ps1
# Takes ~2–3 min for 60 layers (100 MB PSD) → run in the background, poll for layers.csv (written last).
#
# How: copy the original JSX to scratch, flip BATCH_OPERATION = true, insert applyBatchPrefs() after EVERY
# `prefs = getSettings();` to override prefs, then call DoJavaScriptFile over COM. The copy MUST come with the file
# "<jsx name>-progress_bar.json" in the same folder (unless the JSX embeds the resource string) — otherwise Photoshop hangs on a resource-error dialog (CPU 0).
# Devs often have 2 PSDs with the same name open (shared drive + repo) → pick the doc whose fullName contains DOC_MATCH.

$JSX_DIR   = Join-Path $PSScriptRoot "..\tools\photoshop"                  # JSX bundled with the skill (canonical copy); change if using an external one
$DOC_MATCH = "SpongeArt"                                                  # substring of the fullName of the doc to export
$ARTBOARD  = "Artboard main"                                               # artboard name
$DEST      = "D:/UnityProject/water-flow-legend/Assets/02_Gameplay/Res/Textures/<Screen>"   # destination folder (forward slashes), 1 artboard = 1 PascalCase folder (e.g. Win, Lose)
$SCRATCH   = "$env:LOCALAPPDATA\Temp\claude\psd-export"

New-Item -ItemType Directory -Force $SCRATCH | Out-Null
$jsxName = "Export Layers To Files (Fast).jsx"
Copy-Item "$JSX_DIR\Export Layers To Files (Fast)-progress_bar.json" $SCRATCH -Force
$src = Get-Content "$JSX_DIR\$jsxName" -Raw -Encoding UTF8
$src = $src -replace 'var BATCH_OPERATION = false;', 'var BATCH_OPERATION = true;'
$src = $src -replace 'prefs = getSettings\(\);', 'prefs = getSettings(); applyBatchPrefs(prefs);'
$hdr = @"
function applyBatchPrefs(p) {
    p.destination = "$DEST"; p.fileType = "PSD"; p.exportArtboard = "$ARTBOARD";
    p.exportLayerTarget = 1; p.nameFiles = 4; p.letterCase = 1;
    p.visibleOnly = true; p.overwrite = true; p.silent = true;
    p.exportCsv = true; p.csvFileName = "layers.csv";
    p.groupsAsFolders = false; p.topGroupAsFolder = false; p.topGroupAsLayer = false; p.ignoreLayers = false;
    p.outputPrefix = ""; p.outputSuffix = ""; p.useDelimiter = false;
    p.exportBackground = false; p.exportForeground = false; p.trim = false; p.scale = false; p.padding = false;
}
"@
[System.IO.File]::WriteAllText("$SCRATCH\$jsxName", $hdr + $src, (New-Object System.Text.UTF8Encoding($false)))
New-Item -ItemType Directory -Force $DEST | Out-Null

$app = New-Object -ComObject Photoshop.Application
$pick = 'var d=null; for (var i=0;i<app.documents.length;i++) if (app.documents[i].fullName.fsName.indexOf("' + $DOC_MATCH + '")>=0) d=app.documents[i]; if(!d) throw "no doc"; app.activeDocument=d; d.fullName.fsName;'
Write-Output ("DOC: " + $app.DoJavaScript($pick))
$t0 = Get-Date
$app.DoJavaScriptFile("$SCRATCH\$jsxName") | Out-Null
Write-Output "EXPORT done in $((Get-Date)-$t0)"
Get-Content "$DEST/layers.csv" | Select-Object -First 5
# Stuck (no return, Photoshop CPU = 0): list the #32770/PSDialogBox windows of the Photoshop PID, read the Static text,
# PostMessage BM_CLICK (0x00F5) to the OK/Transform button. Usual causes: missing progress-bar json, missing font.
