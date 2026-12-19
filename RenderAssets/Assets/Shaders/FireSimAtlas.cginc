#ifndef VEFX_FIRE_SIM_ATLAS
#define VEFX_FIRE_SIM_ATLAS
#ifdef VEFX_DENSE
// Last intact key per run, from the same bounds used by FireSim.Whole.
float4 _SimGroundLast, _SimAirLast, _SimNukeLast;
float FireSimSample(float clock, bool ground, float variant, out float count)
{
    bool nuclear = variant > 3.5;
    count = nuclear ? 136 : 128;
    float last = nuclear ?
        (variant < 4.5 ? _SimNukeLast.x : variant < 5.5 ? _SimNukeLast.y : _SimNukeLast.z) :
        ground ? (variant < 0.5 ? _SimGroundLast.x : variant < 1.5 ? _SimGroundLast.y :
                  variant < 2.5 ? _SimGroundLast.z : _SimGroundLast.w) :
        (variant < 0.5 ? _SimAirLast.x : _SimAirLast.y);
    float f = clamp(clock, 0, last);
    float a = floor(f);
    // Use integer numerators to match half-up rounding at the anchor frames.
    float2 slots = floor((float2(a,a+1) * (count-1) + 0.5*last) / last);
    return lerp(slots.x, slots.y, f-a);
}

// Eight snapshots per row. Keep trilinear filtering within each snapshot.
float3 FireSimUV(float4 dims, float3 s, float frame)
{
    float row = floor(frame * 0.125);
    float column = frame - 8 * row;
    float2 local = clamp(s.xz * dims.xz, 0.5, dims.xz - 0.5) / dims.xz;
    return float3((column + local.x) * 0.125, s.y, (row + local.y) * (8 / dims.w));
}
#endif
#endif
