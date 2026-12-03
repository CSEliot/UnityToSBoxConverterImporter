# Reference-render oracle for visual validation

Source: `Documentation/unity-camera-1..4*.png`, downscaled to 864x540 JPEGs under
`C:/Users/Eliot/AppData/Local/hermes/profiles/hermes-sbox/cache/scratch/ref-thumbs/`.
Read by an independent vision subagent on 2026-12-01. All hex values are sRGB measurements on the
thumbnails, not literal engine values; judge with +/-12-16 per channel tolerance.

## Global

Stylized low-poly pastoral look: chunky faceted geometry, big clean colour blocks, no photoreal
micro-detail, no sun disc, no lens flare, no bloom halo, no fog bank, no vignette. Two light states:
C1/C2 flat warm daylight; C3/C4 golden hour with a legible sky gradient. Water is dark and matte,
never a bright blue sky mirror. Palette: saturated yellow-green grass, orange/amber canopies,
salmon-pink bare earth, grey faceted rock.

## Camera 1 - full world overview

High-angle overhead orbit, no sky or horizon; top edge is terrain. No sun disc. Water is a small
central pond with one island and one green tree; dark matte brown, darkest 2% #4B3406, no sky
reflection, no specular sun, no second sun. Pale ribbons are dry watercourses/dirt #C1865C to
#E79A8A, not reflective water. Vegetation: sparse discrete copses, roughly 30-40% coverage by eye,
canopy shadow #3E3004, lit #CAA60A, some green crowns #687B06. Grass open mustard meadow mean
#B09007, sunlit #D5B208. Bare earth mean #C1865C, bright #E79A8A. Exposure mean L 131, p1 44,
p50 138, p99 172, 0.0% pixels >=250, 0.0% pixels with B>R+5.

## Camera 2 - pond, sunlight reflection, grasses on water's edge

Low bank camera, water fills lower 55-60%, no sky in frame; top strip #82791C to #B98B37. No sun
disc; exactly ONE blown specular blob low-left, core #FEF9E0 to #FFFFFF, 2.4% of frame at L>=250,
no second sun or mirrored hard disc. Water shallow murky green-brown mean #4B5735, dark side
#485534, translucent with bed stones visible, weak mirror reflecting green land rather than sky.
Lily pads #5C673C with small purple/pink blossoms. Island tree right of centre, green canopy
~#4E6705, faceted. Reeds at waterline shift yellow-green to red-brown/orange; island reeds mean
#7A651E, sunlit #AF9D2F. Continuous treeline behind with no sky gaps; far field orange/red/yellow
wildflower carpet mean #B28830. Bank rocks pale grey/tan/pink ~#9E8C7A. Exposure mean L 114, p1 54,
p99 255, 2.4% clipped.

## Camera 3 - medium density trees, footpath, windmills

Eye level on path, horizon 28-33% down, three backlit windmills near-silhouette on ridge. Sky smooth
vertical gradient, no sun disc; centre-column row means y0 #999DBC, y80 #D5A6A3, y140 #EAA78C;
flat elongated pink-white cloud bands upper left/right. No water. Low warm backlight from left.
Medium density grove, canopies touch but sky/ground show between trunks; orange canopy core
#BA7628, shadow #6A4A0E, some green crowns #687B06; slender white birch trunks #C8ADB9 with dark
banding. Foreground grass lush yellow-green mean #657A1E, sunlit #A2A139, small white/pink/yellow
wildflowers. Grey faceted boulders ~#7E8478; path grey cobble #506358 turning reddish-brown dirt
up-slope. Exposure mean L 130, p1 67, p99 200, 0.0% clipped.

## Camera 4 - meadow, scarecrow, sunset, slight trees

Low camera inside flower field, horizon 42-46% down, scarecrow left of centre at ~38% height. Sky
gradient with real blue at top; centre-column row means y0 #6680A7, y80 #9D9CBB, y160 #B69AA7,
y220 #E3A491; sparse flat white/pink-lilac clouds. No sun disc; warm low horizon glow right of
centre. No water. Continuous dense orange flower carpet filling bottom ~45%, core #E77816, dark
stems/shadows to #372F08, no bare ground. Right-hand trees moderate density, dark green #3A3B10 to
lime with one orange crown; slope grass #93871B. Grey-blue faceted boulders #534F53 on right slope;
small pale blue-grey trilithon stones on far ridge. Exposure mean L 128, p1 35, p99 189, 0.0%
clipped; deepest shadows of the four but not crushed.

## Pass/fail checklist for s&box captures

Global:
- No sun disc, flare, ghosting, god rays, bloom halo or vignette.
- Foliage reads as faceted chunky clusters, not alpha-card grass blades or photoreal leaf textures.
- Water in C1/C2 is dark and matte; fail if bright blue sky mirror.
- No fog bank/haze wall or sky banding.
- Frame mean luminance 100-145 in all four.
- C1 ~0% pixels with B>R+5; C2 water/grass blue channel at least 10 below green.

C1:
- No sky/horizon; top edge terrain.
- Mean L 131 +/-8, p99 <=185, 0 px >=250.
- Meadow mean #B09007 +/-14, sunlit #D5B208.
- Bare earth #C1865C +/-14.
- Pond water darker than #5A4020 mean, no sky colour or bright specular.
- Exactly one island with one green tree.
- At least six discrete copses with clear empty meadow; canopy shadow <=#3E3004.
- Fail if trees become a uniform carpet or any blue appears.

C2:
- No sky; top strip #82791C-#B98B37.
- Exactly ONE blown highlight low-left, >=1.5% frame at L>=250, white core #FEF9E0-#FFFFFF.
- Water mean #4B5735 +/-12, pond bed stones visible.
- Island tree right of centre, green canopy #4E6705 +/-18, faceted.
- Reeds show yellow-green to red-brown/orange transition.
- At least three lily-pad clusters with purple/pink blossoms.
- Continuous treeline behind with no sky gap.
- Fail on second sun/specular blob or mirrored hard sun disc.

C3:
- Sky rows within +/-12 of #999DBC / #D5A6A3 / #EAA78C.
- Exactly three windmills on ridge, backlit.
- Stone/cobble path bottom centre turning to dirt up-slope.
- At least eight white birch trunks #C8ADB9 +/-16.
- Orange canopy core #BA7628 +/-16 with some green crowns.
- Grass mean #657A1E +/-14, sunlit #A2A139.
- 0 px >=250, p1 >=60, shadows not crushed.

C4:
- Sky rows within +/-12 of #6680A7 / #B69AA7 / #E3A491.
- Flower carpet >=40% frame, core #E77816 +/-16, no bare ground.
- Scarecrow ~38% height, left of centre, blue hat, pale face, red scarf.
- At least three grey-blue rocks #534F53 +/-18 on right slope.
- Distant trilithon stones visible on far ridge.
- Dark canopy #3A3B10 upper right, not blocking sky.
- 0 px >=250.

Framing: C1 overhead orbit with sky out; C2 low bank with water lower half; C3 eye-level path with
horizon upper third; C4 low camera inside flowers. Sharp corner to corner; no lens distortion,
chromatic aberration or near-field depth-of-field blur.

Not measurable from thumbnails: trees per square metre, grass blades, sun angular size, exact FOV,
anti-aliasing quality, shadow-map resolution, cloud count beyond "sparse", and any C2 sky value
because sky is out of frame.
