"""Builds an sbix font from a CBDT/CBLC font: the same PNG strike as an sbix strike, with empty glyf outlines (issue #685).

Usage: python3 -I cbdt_to_sbix.py noto-color-emoji-cbdt.ttf noto-color-emoji-sbix.ttf (needs fontTools).
"""
import sys
from fontTools.ttLib import TTFont, newTable
from fontTools.ttLib.tables._g_l_y_f import Glyph
from fontTools.ttLib.tables.sbixStrike import Strike
from fontTools.ttLib.tables.sbixGlyph import Glyph as SbixGlyph

source, target = sys.argv[1], sys.argv[2]
font = TTFont(source)
cbdt = font["CBDT"]
cblc = font["CBLC"]
order = font.getGlyphOrder()
strike_size = cblc.strikes[0].bitmapSizeTable
ppem = strike_size.ppemY
sbix = newTable("sbix")
sbix.version = 1
sbix.flags = 1
strike = Strike(ppem=ppem, resolution=72)
for name, bitmap in cbdt.strikeData[0].items():
    metrics = bitmap.metrics
    png = bitmap.imageData
    origin_x = metrics.BearingX if hasattr(metrics, "BearingX") else metrics.horiBearingX
    bearing_y = metrics.BearingY if hasattr(metrics, "BearingY") else metrics.horiBearingY
    strike.glyphs[name] = SbixGlyph(glyphName=name, graphicType="png ", originOffsetX=origin_x, originOffsetY=bearing_y - metrics.height, imageData=png)
for name in order:
    if name not in strike.glyphs:
        strike.glyphs[name] = SbixGlyph(glyphName=name)
sbix.strikes = {ppem: strike}
del font["CBDT"]
del font["CBLC"]
font["sbix"] = sbix
glyf = newTable("glyf")
glyf.glyphs = {name: Glyph() for name in order}
glyf.glyphOrder = order
font["glyf"] = glyf
font["loca"] = newTable("loca")
maxp = font["maxp"]
maxp.tableVersion = 0x00010000
for field in ("maxPoints", "maxContours", "maxCompositePoints", "maxCompositeContours", "maxZones", "maxTwilightPoints", "maxStorage",
              "maxFunctionDefs", "maxInstructionDefs", "maxStackElements", "maxSizeOfInstructions", "maxComponentElements", "maxComponentDepth"):
    setattr(maxp, field, 0)
maxp.maxZones = 1
font["head"].indexToLocFormat = 0
font.save(target)
