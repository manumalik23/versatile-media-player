param([string]$VlcDir)
$ErrorActionPreference='Stop'
$env:PATH="$VlcDir;$env:PATH"
$env:VLC_PLUGIN_PATH=Join-Path $VlcDir 'plugins'
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class PluginCache {
    [DllImport("libvlc.dll", CallingConvention=CallingConvention.Cdecl)]
    public static extern IntPtr libvlc_new(int count, string[] args);
    [DllImport("libvlc.dll", CallingConvention=CallingConvention.Cdecl)]
    public static extern void libvlc_release(IntPtr instance);
}
"@
$instance=[PluginCache]::libvlc_new(3,@('--ignore-config','--no-media-library','--reset-plugins-cache'))
if ($instance -eq [IntPtr]::Zero) { throw 'LibVLC failed to initialize' }
[PluginCache]::libvlc_release($instance)
if (!(Test-Path "$VlcDir\plugins\plugins.dat")) { throw 'Missing plugins.dat' }
