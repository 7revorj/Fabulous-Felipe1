#ifndef GHASTLY_CLUB_COMMON
#define GHASTLY_CLUB_COMMON

// Globals written every frame by ClubAtmosphere (Shader.SetGlobal*).
#define CLUB_MAX_BEAMS 12
float4 _ClubBeamSeg[CLUB_MAX_BEAMS];   // xy = fixture, zw = where the beam meets the floor
float4 _ClubBeamCol[CLUB_MAX_BEAMS];   // rgb = colour, a = intensity (already includes Calm)
float  _ClubBeamCount;
float  _ClubBeamSpread;                // cone radius at the floor, as a fraction of the beam's length
float4 _ClubWashA;                     // hot pink haze
float4 _ClubWashB;                     // teal haze
float  _ClubStrobe;                    // 0..1, the current strobe pulse (already scaled by StrobeIntensity)
float4 _ClubStrobeCol;                 // white / lavender
float  _ClubLive;                      // 1 normally, lower while Calm
float  _ClubTime;                      // seconds (unscaled)
float  _ClubBarPhase;                  // 0..1 through the bar

float ClubHash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

// The pink->teal colour wash at a world position: a slow wave across the room that drifts over time.
float3 ClubWash(float2 p)
{
    float w = 0.5 + 0.5 * sin(p.x * 0.19 + p.y * 0.08 + _ClubTime * 0.11);
    return lerp(_ClubWashA.rgb, _ClubWashB.rgb, w);
}

// How far inside beam i's cone p is (0 outside .. 1 on the axis). along = 0 at the fixture, 1 at the floor.
// toAxis = vector from p to the nearest point on the beam's axis.
float ClubCone(float2 p, int i, out float along, out float2 toAxis)
{
    float4 s = _ClubBeamSeg[i];
    float2 a = s.xy, ab = s.zw - s.xy;
    float len2 = max(dot(ab, ab), 1e-4);
    float rawT = dot(p - a, ab) / len2;
    float t = saturate(rawT);
    float2 c = a + ab * t;
    toAxis = c - p;
    float r = lerp(0.07, _ClubBeamSpread * sqrt(len2), t);
    float q = length(toAxis) / r;
    float k = exp(-q * q * 3.0) * saturate(1.25 - q);   // soft-edged cone, brightest on the axis
    along = t;
    // Hard-ish start at the lens, soft stop where it meets the floor.
    return k * smoothstep(-0.01, 0.03, rawT) * smoothstep(1.06, 0.97, rawT);
}

#endif
