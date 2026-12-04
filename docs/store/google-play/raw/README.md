# Raw phone captures

Put the raw screenshots from a phone running the current build here, named as in
`tools/store/captions.json` (01-base.png … 06-events.png), then run
`python tools/store/make_store_graphics.py`.

Capture with the phone on USB debugging:

    adb exec-out screencap -p > docs/store/google-play/raw/01-base.png

Use a real account with a grown base, hide the "Development Build" mark (release build),
and avoid other players' names or chat text you have no permission to show.
