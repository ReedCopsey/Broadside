#!/bin/sh
# Rebuilds the color font subsets of this directory (issue #685) from the fonts' official repositories, with fontTools
# (pyftsubset 4.62). Downloads go to a fresh directory outside the repository; the fonts are read only, never run.
set -eu
here="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d)"
noto=https://raw.githubusercontent.com/googlefonts/noto-emoji/v2.051/fonts
bungee=https://raw.githubusercontent.com/google/fonts/3be84ecb1cb6f259e6766badc72d86fcb28f5232/ofl/bungeecolor
curl -sfL -o "$work/Noto-COLRv1.ttf" "$noto/Noto-COLRv1.ttf"
curl -sfL -o "$work/NotoColorEmoji.ttf" "$noto/NotoColorEmoji.ttf"
curl -sfL -o "$work/BungeeColor-Regular.ttf" "$bungee/BungeeColor-Regular.ttf"
emoji='--unicodes=U+0020,U+1F600,U+1F468,U+1F469,U+1F467,U+200D,U+2764 --layout-features=* --name-IDs=*'
pyftsubset "$work/Noto-COLRv1.ttf" $emoji --no-hinting --output-file="$here/noto-color-emoji-colrv1.ttf"
pyftsubset "$work/NotoColorEmoji.ttf" $emoji --output-file="$here/noto-color-emoji-cbdt.ttf"
pyftsubset "$work/BungeeColor-Regular.ttf" --text=HI --layout-features= --no-hinting --name-IDs='*' --drop-tables+=DSIG,GPOS \
    --output-file="$here/bungee-color-colrv0.ttf"
python3 -I "$here/cbdt_to_sbix.py" "$here/noto-color-emoji-cbdt.ttf" "$here/noto-color-emoji-sbix.ttf"
rm -rf "$work"
