Shader "DuskPatrol/DuskSky"
{
    Properties
    {
        _TerrainTex ("Terrain", 2D) = "black" {}
        _CloudTex ("Cloud", 2D) = "black" {}
        _CloudOff ("Cloud Offset", Vector) = (0,0,0,0)
        _Plane ("Plane Position", Vector) = (0,0,0,0)
        _PFwd ("Plane Forward", Vector) = (0,0,1,0)
        _PRight ("Plane Right", Vector) = (1,0,0,0)
        _PSpan ("Plane Span", Float) = 1
        _PSc ("Plane Scale", Float) = 1.3
        _Ceil ("Cloud Ceiling", Float) = 100000
        _Blast0 ("Blast 0", Vector) = (0,0,0,-1)
        _Blast1 ("Blast 1", Vector) = (0,0,0,-1)
        _Blast2 ("Blast 2", Vector) = (0,0,0,-1)
        _Blast3 ("Blast 3", Vector) = (0,0,0,-1)
        _Blast4 ("Blast 4", Vector) = (0,0,0,-1)
        _Blast5 ("Blast 5", Vector) = (0,0,0,-1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _TerrainTex;
            sampler2D _CloudTex;
            float2 _CloudOff;
            float4 _CameraWorldPos;
            float4 _Plane;
            float3 _PFwd;
            float3 _PRight;
            float _PSpan;
            float _PSc;
            float _Ceil;
            float4 _Blast[6];

            static const float3 SUN_L = normalize(float3(-0.7474 * 0.8903, 0.4540, -0.6644 * 0.8903));
            static const float3 SUN_V = normalize(float3(-0.7474 * 0.9893, 0.14834, -0.6644 * 0.9893));
            static const float3 SUN_P = normalize(float3(-0.7474 * 0.6428, 0.76604, -0.6644 * 0.6428));
            static const float L = 10240.0;
            static const float LC = 5120.0;
            static const float HMIN = -96.0;
            static const float HSPAN = 512.0;
            static const float HMAX = 350.0;
            static const float CB = 215.0;
            static const float CT = 80.0;
            static const float C0 = 0.52;
            static const float2 E1 = float2(0.7474, 0.6644);
            static const float2 E2 = float2(-0.6644, 0.7474);
            static const float FAR = 9000.0;

            #define C(r,g,b) (float3(r,g,b)/255.0)

            struct Attributes
            {
                float4 vertex : POSITION;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 direction : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(input.vertex);
                output.direction = input.vertex.xyz;
                return output;
            }

            float hash12(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            float vnoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(hash12(i), hash12(i + float2(1,0)), f.x),
                            lerp(hash12(i + float2(0,1)), hash12(i + float2(1,1)), f.x), f.y);
            }

            float bayer4(float2 fc)
            {
                int2 i = int2(fc) & 3;
                const int m[16] = {0,8,2,10,12,4,14,6,3,11,1,9,15,7,13,5};
                return (float(m[i.x + i.y * 4]) + 0.5) / 16.0;
            }

            float2 tuv(float2 xz)
            {
                return float2(dot(xz,E1), dot(xz,E2)) / L;
            }

            float dec(float4 s)
            {
                return (s.r * 65280.0 + s.g * 255.0) / 65535.0 * HSPAN + HMIN;
            }

            float hgt(float2 xz, float lod)
            {
                return dec(tex2Dlod(_TerrainTex, float4(tuv(xz), 0, lod)));
            }

            float cfield(float2 xz, float lod)
            {
                return tex2Dlod(_CloudTex, float4(float2(dot(xz,E1), dot(xz,E2)) / LC + _CloudOff, 0, lod)).r;
            }

            float cloudTop(float n)
            {
                float f = (n - C0) / (1.0 - C0);
                return CB + CT * (f > 0.0 ? sqrt(f) * (0.42 + 0.58 * f) : f * 3.0);
            }

            float3 pick4(float3 a, float3 b, float3 c, float3 d, float light, float dither)
            {
                float i = clamp(floor(clamp(light, 0.0, 0.999) * 4.0 + (dither - 0.5) * 0.6), 0.0, 3.0);
                return i < 0.5 ? a : i < 1.5 ? b : i < 2.5 ? c : d;
            }

            float3 skyGrad(float y)
            {
                float3 color = lerp(C(255,226,160), C(252,200,134), smoothstep(-0.02, 0.05, y));
                color = lerp(color, C(238,164,134), smoothstep(0.04, 0.16, y));
                color = lerp(color, C(190,150,172), smoothstep(0.14, 0.32, y));
                color = lerp(color, C(124,140,188), smoothstep(0.28, 0.58, y));
                color = lerp(color, C(72,104,168), smoothstep(0.5, 1.0, y));
                return color;
            }

            float3 skyBase(float3 rd)
            {
                float3 color = skyGrad(rd.y);
                float az = dot(normalize(rd.xz + 1e-5), normalize(SUN_V.xz)) * 0.5 + 0.5;
                float low = 1.0 - smoothstep(0.0, 0.45, rd.y);
                color = lerp(color, color * float3(1.06,1.03,0.92) + float3(0.07,0.035,0), pow(az, 4.0) * low);
                color = lerp(color, lerp(C(150,140,190), color, 0.55), pow(1.0 - az, 1.6) * low);
                return color;
            }

            float planeShadow(float3 p)
            {
                float3 v = _Plane.xyz - p;
                float s = dot(v, SUN_P);
                if (s < 0.0)
                    return 1.0;
                float3 q = v - s * SUN_P;
                float lx = abs(dot(q, _PRight)) / (max(_PSpan, 0.2) * _PSc);
                float lz = dot(q, _PFwd) / _PSc;
                float body = step(lx, 2.2) * step(-9.6, lz) * step(lz, 4.0) + step(lx, 0.8) * step(4.0, lz) * step(lz, 10.4);
                float wing = step(lx, clamp((2.9 - lz) * 0.95, 0.0, 6.8)) * step(-5.2, lz) * step(lz, 2.9);
                float tail = step(lx, 4.4) * step(-9.4, lz) * step(lz, -6.4);
                return 1.0 - min(body + wing + tail, 1.0) * (1.0 - smoothstep(420.0, 900.0, s));
            }

            float cloudShadow(float3 p)
            {
                float2 q = p.xz + SUN_P.xz / SUN_P.y * (CB + 22.0 - p.y);
                return 1.0 - smoothstep(C0 - 0.015, C0 + 0.05, cfield(q, 0.5));
            }

            float3 blastMark(float3 color, float3 p, bool water, float dither)
            {
                for (int i = 0; i < 6; i++)
                {
                    float age = _Blast[i].w;
                    if (age < 0.0)
                        continue;
                    float distanceToBlast = length(p.xz - _Blast[i].xz);
                    if (distanceToBlast > 150.0)
                        continue;
                    float ring = (1.0 - smoothstep(0.0, 3.4, abs(distanceToBlast - age * 80.0))) * (1.0 - smoothstep(0.3, 1.2, age));
                    if (ring > dither)
                        color = lerp(color, C(255,246,224), 0.9);
                    float n = hash12(floor(p.xz / 2.2) + float2(i,i));
                    if (water)
                    {
                        float foam = (1.0 - smoothstep(10.0, 22.0, distanceToBlast + n * 7.0)) * (1.0 - smoothstep(0.6, 4.0, age));
                        if (foam > dither)
                            color = lerp(color, C(255,246,226), 0.85);
                    }
                    else
                    {
                        float scorch = (1.0 - smoothstep(10.0, 22.0, distanceToBlast + n * 7.0)) * (1.0 - smoothstep(16.0, 28.0, age));
                        color = lerp(color, C(46,32,48), scorch * 0.85);
                        float ember = (1.0 - smoothstep(5.0, 13.0, distanceToBlast + n * 7.0)) * (1.0 - smoothstep(0.6, 6.0, age));
                        if (ember > dither)
                            color = C(255,100,48);
                    }
                }
                return color;
            }

            fixed4 frag(Varyings input) : SV_Target
            {
                float dither = 0.5 + (bayer4(input.position.xy) - 0.5) * 0.12;
                float3 rd = normalize(input.direction);
                float3 ro = _CameraWorldPos.xyz;
                float tWater = rd.y < -1e-5 ? ro.y / -rd.y : 1e9;
                float tmax = min(FAR, tWater);
                float t = 0.0;
                float tHit = -1.0;
                bool canMarch = true;
                if (ro.y > HMAX)
                {
                    if (rd.y >= 0.0)
                        canMarch = false;
                    else
                        t = (ro.y - HMAX) / -rd.y;
                }
                if (canMarch)
                {
                    float previous = t;
                    for (int i = 0; i < 64; i++)
                    {
                        if (t > tmax)
                            break;
                        float3 p = ro + rd * t;
                        if (p.y > HMAX + 2.0 && rd.y > 0.0)
                            break;
                        float lod = clamp(log2(t / 500.0), 0.0, 5.0);
                        float heightDelta = p.y - hgt(p.xz, lod);
                        if (heightDelta < 0.0012 * t + 0.02)
                        {
                            float a = previous;
                            float b = t;
                            for (int k = 0; k < 5; k++)
                            {
                                float middle = 0.5 * (a + b);
                                float3 q = ro + rd * middle;
                                if (q.y - hgt(q.xz, lod) < 0.0)
                                    b = middle;
                                else
                                    a = middle;
                            }
                            tHit = b;
                            break;
                        }
                        previous = t;
                        t += max(heightDelta * 0.42, 0.35 + t * 0.0045);
                    }
                }

                bool water = false;
                if (tHit < 0.0 && tWater < FAR)
                {
                    tHit = tWater;
                    water = true;
                }
                if (tHit > 0.0 && !water && (ro + rd * tHit).y < 0.0)
                {
                    tHit = tWater;
                    water = true;
                }

                float tCloud = -1.0;
                bool underCloud = false;
                {
                    float limit = tHit > 0.0 ? tHit : FAR;
                    float lower = CB - 5.0;
                    float upper = min(CB + CT + 2.0, _Ceil);
                    float t0 = 0.0;
                    float t1 = limit;
                    bool valid = true;
                    if (abs(rd.y) < 1e-4)
                        valid = ro.y > lower && ro.y < upper;
                    else
                    {
                        float a = (lower - ro.y) / rd.y;
                        float b = (upper - ro.y) / rd.y;
                        t0 = max(min(a,b), 0.0);
                        t1 = min(max(a,b), limit);
                    }
                    if (valid && t1 > t0)
                    {
                        t1 = min(t1, t0 + 5600.0);
                        float current = t0 + 0.3;
                        float previous = current;
                        for (int i = 0; i < 24; i++)
                        {
                            if (current > t1)
                                break;
                            float3 p = ro + rd * current;
                            float lod = clamp(log2(current / 600.0), 0.0, 4.0);
                            float top = cloudTop(cfield(p.xz, lod));
                            float delta = p.y - top;
                            if (delta < 0.0 && top > CB)
                            {
                                float a = previous;
                                float b = current;
                                for (int k = 0; k < 5; k++)
                                {
                                    float middle = 0.5 * (a + b);
                                    float3 q = ro + rd * middle;
                                    float cloudHeight = cloudTop(cfield(q.xz, lod));
                                    if (q.y < cloudHeight && cloudHeight > CB)
                                        b = middle;
                                    else
                                        a = middle;
                                }
                                tCloud = b;
                                underCloud = (ro + rd * b).y < CB + 1.5 && rd.y > 0.0;
                                break;
                            }
                            previous = current;
                            current += clamp(abs(delta) * 0.4, 2.0 + current * 0.012, 22.0 + current * 0.03);
                        }
                    }
                }

                float3 color;
                float fogDistance = -1.0;
                float3 horizon = skyBase(normalize(float3(rd.x, 0.012, rd.z)));
                if (tCloud > 0.0)
                {
                    float3 p = ro + rd * tCloud;
                    fogDistance = tCloud;
                    float lod = clamp(log2(tCloud / 600.0), 0.0, 4.0);
                    float e = 7.0 + tCloud * 0.004;
                    float n0 = cfield(p.xz, lod);
                    float tx = cloudTop(cfield(p.xz + float2(e,0), lod)) - cloudTop(cfield(p.xz - float2(e,0), lod));
                    float tz = cloudTop(cfield(p.xz + float2(0,e), lod)) - cloudTop(cfield(p.xz - float2(0,e), lod));
                    float3 normal = normalize(float3(-tx, 2.0 * e, -tz));
                    float height = clamp((p.y - CB) / CT, 0.0, 1.0);
                    float light = 0.40 + 0.42 * max(dot(normal, SUN_L), 0.0) + 0.30 * height;
                    light -= step(frac(height * 5.0 + 0.45), 0.14) * 0.085;
                    if (underCloud)
                        light = 0.12 + 0.1 * n0;
                    light *= lerp(1.0, planeShadow(p), 0.5);
                    color = pick4(C(150,120,168), C(228,168,168), C(255,228,200), C(255,250,238), light, dither);
                }
                else if (tHit > 0.0)
                {
                    float3 p = ro + rd * tHit;
                    fogDistance = tHit;
                    float lod = clamp(log2(tHit / 700.0), 0.0, 5.0);
                    float4 terrain = tex2Dlod(_TerrainTex, float4(tuv(p.xz), 0, lod));
                    float height = dec(terrain);
                    float baked = terrain.b;
                    float biome = terrain.a;
                    float light = (1.0 - smoothstep(0.25, 0.75, baked + (dither - 0.5) * 0.3)) * cloudShadow(p);
                    float shadow = planeShadow(p);
                    float fade = smoothstep(2200.0, 500.0, tHit);
                    if (water)
                    {
                        float depth = -height;
                        float n1 = vnoise(p.xz * 0.018 + _Time.y * 0.03);
                        float n2 = vnoise(p.xz * 0.09 - _Time.y * 0.06);
                        float d = depth + (n1 - 0.5) * 7.0 + (n2 - 0.5) * 2.5 * fade + (dither - 0.5) * 1.6;
                        color = d < 2.6 ? C(150,222,190) : d < 7.5 ? C(72,178,170) : d < 19 ? C(38,128,152) : d < 44 ? C(30,86,134) : C(24,54,104);
                        float fresnel = pow(1.0 - max(-rd.y, 0.0), 4.0);
                        float3 reflected = reflect(rd, normalize(float3((n2 - 0.5) * 0.10, 1.0, (n1 - 0.5) * 0.10)));
                        color = lerp(color, skyBase(reflected), fresnel * 0.82);
                        color = lerp(color * float3(0.56,0.60,0.86), color, light);
                        color = lerp(color * float3(0.42,0.44,0.66), color, shadow);
                        float foam = 0.9 + 0.7 * sin(_Time.y * 1.1 + n1 * 14.0);
                        if (depth < foam * fade + 0.4 && hash12(floor(p.xz / 2.0) + floor(_Time.y * 1.0)) > 0.25)
                            color = lerp(C(255,244,220), color, 0.12 + 0.3 * (1.0 - light));
                        float2 cellPosition = float2(dot(p.xz,float2(0.94,0.06)), dot(p.xz,float2(-0.06,0.94))) / float2(7.0,2.0);
                        float2 cell = floor(cellPosition);
                        float2 fraction = frac(cellPosition);
                        float random = hash12(cell);
                        float sunPath = pow(max(dot(reflected, SUN_V), 0.0), 60.0);
                        float threshold = 0.992 - sunPath * 0.6 + smoothstep(600.0, 2600.0, tHit) * 0.02;
                        threshold += (1.0 - smoothstep(600.0, 2600.0, tHit)) * 0.03;
                        threshold -= (1.0 - smoothstep(400.0, 1200.0, tHit)) * 0.01;
                        float twinkle = hash12(cell + floor(_Time.y * 0.8 + random * 9.0));
                        if (twinkle > threshold && tHit > 40.0 && abs(fraction.y - 0.5) < 0.34 && (fraction.x > 0.15 || sunPath > 0.2))
                            color = lerp(C(255,244,220), color, 0.5 + 0.3 * light);
                        color = blastMark(color, p, true, dither);
                    }
                    else
                    {
                        float e = 5.0 + tHit * 0.004;
                        float3 normal = normalize(float3(hgt(p.xz - float2(e,0),lod) - hgt(p.xz + float2(e,0),lod), 2.0 * e,
                            hgt(p.xz - float2(0,e),lod) - hgt(p.xz + float2(0,e),lod)));
                        float2 crownPosition = p.xz / 4.4 + float2(vnoise(p.xz * 0.085), vnoise(p.xz * 0.085 + 31.7) - 0.5) * 2.0;
                        float2 cell = floor(crownPosition);
                        float2 fraction = frac(crownPosition);
                        float random1 = hash12(cell);
                        float random2 = hash12(cell + 91.7);
                        float noise1 = vnoise(p.xz * 0.011);
                        float noise2 = vnoise(p.xz * 0.045);
                        float noise3 = vnoise(p.xz * 0.0045);
                        float slope = 1.0 - normal.y;
                        float terrainHeight = height + (noise2 - 0.5) * 12.0 + (random1 - 0.5) * 3.0 * fade;
                        float landLight = 0.13 + 0.25 * normal.y + 0.66 * max(dot(normal,SUN_L),0.0) * light;
                        landLight += (frac(terrainHeight / 15.0) - 0.5) * 0.07;
                        landLight *= lerp(0.5, 1.0, shadow);
                        float crown = ((1.0 - fraction.x) + (1.0 - fraction.y) - 1.0) * 0.30 + (random1 - 0.5) * 0.22;
                        float forest = biome * 0.75 + noise1 * 0.5;
                        if (terrainHeight > 224.0 + slope * 70.0)
                        {
                            color = pick4(C(124,122,178), C(196,180,208), C(244,222,210), C(255,250,232), landLight + 0.08, dither);
                        }
                        else if (slope > 0.34 || terrainHeight > 192.0)
                        {
                            landLight += (random1 - 0.5) * 0.10 * fade - step(frac(terrainHeight / 10.0), 0.25) * 0.05;
                            color = pick4(C(62,52,88), C(112,96,120), C(166,148,138), C(214,196,168), landLight, dither);
                        }
                        else if (terrainHeight < 4.5)
                        {
                            color = pick4(C(126,100,112), C(186,154,112), C(228,196,142), C(248,196,160), landLight, dither);
                        }
                        else if (forest > 0.52)
                        {
                            landLight += crown * fade;
                            float patch = vnoise(p.xz * 0.0052 + 17.0) + (random2 - 0.5) * 0.16;
                            float autumn = vnoise(p.xz * 0.0105 + 71.0) + (random2 - 0.5) * 0.10;
                            if (terrainHeight > 104.0 + noise1 * 46.0 || noise3 > 0.66 || random2 > 0.955)
                                color = pick4(C(22,42,60), C(30,70,66), C(44,104,78), C(96,152,88), landLight, dither);
                            else if (patch > 0.60)
                                color = pick4(C(78,58,56), C(170,122,42), C(230,176,48), C(252,216,96), landLight, dither);
                            else if (autumn > 0.60)
                                color = pick4(C(64,30,56), C(132,40,50), C(198,62,56), C(240,124,74), landLight, dither);
                            else
                                color = pick4(C(56,38,58), C(138,66,38), C(222,112,40), C(248,168,60), landLight, dither);
                        }
                        else if (terrainHeight < 16.0 && biome > 0.47)
                        {
                            landLight += crown * fade;
                            color = pick4(C(40,64,72), C(78,116,82), C(170,142,106), C(220,200,130), landLight, dither);
                        }
                        else
                        {
                            landLight += crown * fade + step(frac(p.x * 0.09), 0.35) * 0.035;
                            color = pick4(C(92,84,88), C(168,146,84), C(220,194,110), C(246,228,150), landLight, dither);
                        }
                        color = blastMark(color, p, false, dither);
                    }
                }
                else
                {
                    color = skyBase(rd);
                    if (rd.y > 0.015)
                    {
                        float2 streakPosition = rd.xz / (rd.y + 0.12) * float2(1.0,3.2);
                        float streaks = vnoise(streakPosition * 0.9 + _Time.y * 0.004) * 0.6 + vnoise(streakPosition * 2.0 + 9.0) * 0.4;
                        float coverage = smoothstep(0.56,0.74,streaks) * smoothstep(0.015,0.09,rd.y) * (1.0 - smoothstep(0.35,0.8,rd.y));
                        color = lerp(color, lerp(C(255,214,170), C(232,154,150), coverage), coverage * 0.8);
                    }
                    float sunDot = dot(rd, SUN_V);
                    color = lerp(color, C(255,232,170), smoothstep(0.978,0.9985,sunDot) * 0.42);
                    if (sunDot > 0.9965)
                        color = C(255,226,150);
                    if (sunDot > 0.99815)
                        color = C(255,250,226);
                }

                if (fogDistance > 0.0)
                {
                    float fog = 1.0 - exp(-max(fogDistance - 520.0, 0.0) / 4600.0);
                    fog = clamp(fog + smoothstep(FAR * 0.72, FAR, fogDistance), 0.0, 1.0);
                    fog = floor(fog * 14.0 + dither) / 14.0;
                    color = lerp(color, horizon, clamp(fog, 0.0, 1.0));
                }
                color = floor(color * 28.0 + dither) / 28.0;
                return fixed4(color, 1.0);
            }
            ENDCG
        }
    }
}
