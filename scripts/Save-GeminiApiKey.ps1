[CmdletBinding()]
param([switch]$Status)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT' -or [string]::IsNullOrWhiteSpace($env:LOCALAPPDATA)) {
    throw 'This credential setup requires a Windows user profile.'
}

$directory = Join-Path $env:LOCALAPPDATA 'RhinoSceneFlow\credentials'
$file = Join-Path $directory 'gemini-api-key.dpapi'

# Windows PowerShell encodes this SecureString as UTF-16LE, then protects it
# with current-user DPAPI. The file contains only the resulting hex blob.
if ($Status) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) {
        Write-Output 'Gemini API key: not configured.'
        return
    }
    $stored = $null
    try {
        $stored = ConvertTo-SecureString -String ([IO.File]::ReadAllText($file))
        if ($stored.Length -eq 0) { throw 'Empty credential' }
        Write-Output 'Gemini API key: saved and decryptable by this Windows user.'
    } catch {
        Write-Output 'Gemini API key: unreadable. Run setup again to replace it.'
        exit 1
    } finally {
        if ($null -ne $stored) { $stored.Dispose() }
    }
    return
}

Write-Host '1. Open https://aistudio.google.com/apikey and sign in.'
Write-Host '2. Copy an existing Gemini API key or select Create API key and choose a project.'
Write-Host '3. Paste the key at the hidden prompt below and press Enter.'
if (Test-Path -LiteralPath $file -PathType Leaf) {
    Write-Host 'A credential is already saved. Submit a new key to replace it, or press Enter to keep it.'
}

$secret = Read-Host 'Gemini API key' -AsSecureString
$temp = $null
$backup = $null
try {
    if ($null -eq $secret -or $secret.Length -eq 0) {
        Write-Host 'No credential was changed.'
        return
    }
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $temp = Join-Path $directory ([Guid]::NewGuid().ToString('N') + '.tmp')
    [IO.File]::WriteAllText($temp, (ConvertFrom-SecureString -SecureString $secret), [Text.Encoding]::ASCII)
    if ([IO.File]::Exists($file)) {
        $backup = $temp + '.bak'
        [IO.File]::Replace($temp, $file, $backup)
    } else {
        [IO.File]::Move($temp, $file)
    }
    Write-Host 'Gemini API key saved with Windows current-user encryption.'
} catch {
    throw 'Windows could not save the Gemini API key. Any existing credential was retained.'
} finally {
    if ($null -ne $secret) { $secret.Dispose() }
    if ($temp) { [IO.File]::Delete($temp) }
    if ($backup) { [IO.File]::Delete($backup) }
}
