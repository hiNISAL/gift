namespace Gift.Cli;

internal static class Help
{
    public const string Text = """
        Gift | Windows GIF recorder
        Usage: gift-cli <command> [options] [--json]

        record    Record and wait for the GIF. Requires --duration SECONDS.
        start     Start recording or open the selector, then return immediately.
        stop      Finish the recording. Accepts --output, --copy and --preview.
        discard   Cancel selection or discard the current recording.
        status    Show the recorder state, elapsed time and last result.
        monitors  List displays and physical pixel coordinates.

        Recording options:
          --select                 Choose an area on screen (default).
          --region X,Y,W,H         Fixed rectangle in virtual desktop pixels.
          --monitor N              Entire display, numbered from 1.
          --duration SECONDS       Stop after 0.1 to 86400 seconds.
          --output FILE.gif        Save to a new local file. Never overwrites.
          --copy                   Copy the GIF file to the clipboard.
          --preview                Open the preview after recording.
          --fps 1..50  --colors 2..256  --cursor on|off

        copy | preview | save --output FILE.gif   Use the last recording in this session.
        config    Show settings or change any of --fps, --colors, --cursor,
                  --language TAG|system and --theme light|dark|system.
        languages List supported language tags.
        show | hide | quit    Show or hide the main window, or exit when idle.
        --help | --version    Show this help or the version.

        Examples:
          gift-cli record --region "100,100,640,360" --duration 5 --output demo.gif
          gift-cli start --monitor 1
          gift-cli status --json
          gift-cli stop --output result.gif --copy
          gift-cli config --language en-GB --theme dark

        Keep Gift.exe beside gift-cli.exe. Recording requires an interactive Windows
        desktop. Gift starts in the tray as needed. Without --output, the GIF is
        temporary. Exit codes: 0 success, 1 failure, 2 invalid arguments, 3 conflict.
        """;
}
