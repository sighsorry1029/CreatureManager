# Only needed when changing the effects. Ordinary mod builds embed the checked-in bundle.
param(
    [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.0.61f1\Editor\Unity.exe",
    [string]$AudioDirectory = (Join-Path $PSScriptRoot 'Foley')
)

$ErrorActionPreference = 'Stop'
$project = Join-Path ([IO.Path]::GetTempPath()) ("CM-ModifierFX-" + [guid]::NewGuid().ToString("N"))
$log = Join-Path $project 'build.log'
$editor = Join-Path $project 'Assets\Editor'
New-Item -ItemType Directory -Path $editor, "$project\Packages", "$project\ProjectSettings" | Out-Null
Copy-Item -Path "$PSScriptRoot\*.cs" -Destination $editor
Copy-Item -LiteralPath "$PSScriptRoot\Blinding.shader" -Destination "$project\Assets"
$audioRoot = (Get-Item -LiteralPath $AudioDirectory).FullName
$clips = @(Get-ChildItem -LiteralPath $audioRoot -File -Recurse |
    Where-Object { $_.Extension -in '.wav', '.ogg' })
if (!$clips.Count) { throw "No WAV or OGG clips found in $audioRoot" }
foreach ($clip in $clips) {
    if ($clip.Directory.Parent.FullName.TrimEnd('\','/') -ne $audioRoot.TrimEnd('\','/')) {
        throw "Each clip must be in one sound folder under $audioRoot. Check $($clip.FullName)"
    }
    $folder = Join-Path "$project\Assets\Audio" $clip.Directory.Name
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    Copy-Item -LiteralPath $clip.FullName -Destination $folder
}
'm_EditorVersion: 6000.0.61f1' | Set-Content -LiteralPath "$project\ProjectSettings\ProjectVersion.txt" -Encoding Ascii
@'
{
  "dependencies": {
    "com.unity.modules.assetbundle": "1.0.0",
    "com.unity.modules.audio": "1.0.0",
    "com.unity.modules.particlesystem": "1.0.0"
  }
}
'@ | Set-Content -LiteralPath "$project\Packages\manifest.json" -Encoding Ascii

$unityArgs = @(
    '-batchmode', '-quit', '-projectPath', ('"{0}"' -f $project),
    '-executeMethod', 'BuildModifierFX.Run', '-logFile', ('"{0}"' -f $log)
)
if (!$PSBoundParameters.ContainsKey('AudioDirectory')) { $unityArgs += '-requireFoley' }
# Wait only for the editor. Its compiler server can outlive a failed batch build.
$process = Start-Process -FilePath $Unity -WindowStyle Hidden -PassThru -ArgumentList $unityArgs
$process.WaitForExit()
$bundle = Join-Path $project 'Output\cm_modifier_fx'
if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $bundle -PathType Leaf)) {
    throw "Unity failed to build modifier effects. See $log"
}
$assets = Join-Path $PSScriptRoot '..\..\assets'
New-Item -ItemType Directory -Path $assets -Force | Out-Null
Copy-Item -LiteralPath $bundle -Destination $assets -Force
Write-Output "Built $bundle. Unity log at $log"
