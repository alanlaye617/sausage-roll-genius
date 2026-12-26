#requires -Version 5.1
# Only remove the consumed request and receipt for this invocation.
param(
    [Parameter(Mandatory)][string]$Root,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{32}$')][string]$Id,
    [Parameter(Mandatory)][ValidateSet('move','cmd','obs','shot')][string]$Kind,
    [Parameter(Mandatory)][string]$Reply
)
switch ($Kind) {
    'move' {
        if ($Reply -notmatch '^(done|blocked|lost|won|transition|manual|interrupted) [0-9]+ undo [0-9]+( \(.*\))?$') { return }
        $suffixes = '.request', '.result'
    }
    'cmd' {
        if ($Reply -notmatch '^(undone [0-9]+( limit| transition)?|restarted|busy|paused|transition|interrupted|refused overworld)$') { return }
        $suffixes = '.cmd.request', '.cmd'
    }
    'obs' {
        if (!$Reply.StartsWith('scene: ') -or $Reply -match '(?m)^error:') { return }
        $suffixes = '.obs.request', '.obs'
    }
    'shot' {
        if (!$Reply.StartsWith('ok ')) { return }
        $suffixes = '.shot.request', '.shot'
    }
}
foreach ($suffix in $suffixes) {
    $path = Join-Path $Root "$Id$suffix"
    try {
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            Remove-Item -LiteralPath $path -ErrorAction Stop
        }
    } catch {
        # A cleanup failure must not invite a retry of an already executed move.
        Write-Warning "Could not clean up $path ($_)"
    }
}
