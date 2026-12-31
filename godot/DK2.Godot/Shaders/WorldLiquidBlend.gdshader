// WorldLiquid.gdshader in WorldBlend's render state: the water while Translucent Water is on, over its bed.
shader_type spatial;
render_mode unshaded, cull_back, blend_mix, depth_draw_never;
#define DK2_BLEND_MIX
#define DK2_LIQUID
// DK2_LIGHT_MODE: WorldScene puts the light mode's defines here (WorldScene.ShaderFor).
#include "res://Shaders/World.gdshaderinc"
