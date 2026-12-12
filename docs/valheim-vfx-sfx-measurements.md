# Valheim과 CreatureManager 효과음 측정표

[제작 가이드와 분석 방법](valheim-vfx-sfx-guide.md) · Windows x64 · Valheim 1.0.32

**CM 측정값은 이전 합성음의 기록이다.** 현재 빌드는 [녹음 기반 효과음](../tools/ModifierFX/Foley.md) 24종과 그 변주를 합해 총 87개를 내장한다. 아래 CM 수치로 현재 출력 음량이나 재생 시간을 판단할 수 없다.

원본의 점화음 4개는 두 프리팹에서 공유하므로 한 번만 기재했다. 첫 표는 원본 28종과 전투 효과 5종의 첫 조정 전후를, 두 번째 표는 포탈 원음 2종과 CM의 공간 이동·부활 효과음을 비교한다. 마지막 표에는 전투 효과 3종의 중심음 재조정 결과를 기록했다. 시간 단위는 초, RMS는 dBFS, 두 주파수 대역 열은 전체 에너지 대비 백분율이다. T50과 T95는 에너지의 절반과 95%가 쌓이는 시점이다. 표의 음량은 AudioSource와 믹서 적용 전의 수치다. 원본 대역 비중은 소수 첫째 자리까지 유효하다.

| 프리팹 또는 버전 | 클립 | 길이 | RMS | T50 | T95 | <250 Hz (%) | ≥2 kHz (%) |
|---|---|---:|---:|---:|---:|---:|---:|
| fx_summon_skeleton_spawn | `TornadoWeapon_BlackHoleLoop` | 3.123 | -13.29 | 1.479 | 2.918 | 61.50 | 3.20 |
| fx_summon_skeleton_spawn | `Skeleton_Spawn_01` | 3.500 | -18.33 | 1.729 | 2.479 | 53.60 | 5.70 |
| fx_summon_skeleton_spawn | `Skeleton_Spawn_02` | 3.250 | -18.94 | 1.534 | 2.453 | 59.30 | 5.90 |
| fx_summon_skeleton_spawn | `Skeleton_Spawn_03` | 3.250 | -18.13 | 1.573 | 2.315 | 51.40 | 5.90 |
| fx_summon_skeleton_spawn | `Skeleton_Spawn_04` | 3.500 | -19.34 | 1.800 | 2.762 | 48.90 | 6.30 |
| fx_summon_skeleton_spawn | `Skeleton_Spawn_05` | 3.875 | -19.77 | 1.850 | 2.732 | 52.90 | 8.20 |
| fx_summon_skeleton_spawn | `Skeleton_Spawn_06` | 3.606 | -18.76 | 1.878 | 2.567 | 41.00 | 7.60 |
| fx_summon_skeleton_spawn | `Enemy_Abomination_Footstep_M_02` | 1.627 | -12.27 | 0.186 | 0.604 | 95.40 | 1.90 |
| fx_summon_skeleton_spawn | `Enemy_Abomination_Footstep_M_03` | 1.627 | -11.96 | 0.171 | 0.578 | 93.30 | 3.60 |
| fx_summon_skeleton_spawn | `Enemy_Abomination_Footstep_M_04` | 1.627 | -12.26 | 0.220 | 0.586 | 92.40 | 4.30 |
| fx_summon_skeleton_spawn | `Enemy_Abomination_Footstep_M_05` | 1.627 | -12.87 | 0.184 | 0.643 | 88.30 | 7.40 |
| fx_summon_start | `Skull_SummonSkeleton_01` | 7.036 | -14.37 | 1.552 | 2.631 | 89.60 | 3.10 |
| fx_summon_start | `Skull_SummonSkeleton_02` | 5.981 | -13.98 | 1.621 | 2.407 | 84.20 | 4.60 |
| fx_summon_start | `Skull_SummonSkeleton_03` | 5.629 | -13.18 | 1.658 | 2.571 | 89.70 | 2.70 |
| fx_summon_start | `Skull_SummonSkeleton_04` | 6.333 | -13.37 | 1.689 | 2.620 | 89.50 | 2.70 |
| Adrenaline1 · Burning | `UI_Player_FireDamage_Ignite_01` | 1.625 | -21.86 | 0.416 | 0.727 | 63.50 | 6.10 |
| Adrenaline1 · Burning | `UI_Player_FireDamage_Ignite_02` | 1.750 | -20.22 | 0.572 | 0.781 | 71.80 | 2.40 |
| Adrenaline1 · Burning | `UI_Player_FireDamage_Ignite_03` | 1.920 | -22.71 | 0.294 | 0.697 | 67.50 | 2.70 |
| Adrenaline1 · Burning | `UI_Player_FireDamage_Ignite_04` | 1.625 | -22.05 | 0.373 | 0.618 | 66.10 | 5.00 |
| fx_Adrenaline1 | `Shield_Generator_Engine_StartUp_01` | 4.496 | -19.95 | 0.483 | 1.064 | 82.10 | 2.90 |
| fx_Adrenaline1 | `Shield_Generator_Engine_StartUp_02` | 4.808 | -19.25 | 0.429 | 1.121 | 86.20 | 2.80 |
| fx_Adrenaline1 | `Shield_Generator_Engine_StartUp_03` | 4.899 | -19.64 | 0.457 | 1.132 | 81.50 | 3.70 |
| fx_StaffShield_Hit | `Weapons_Protector_Shield_Impact_01` | 3.156 | -21.11 | 0.168 | 0.493 | 87.20 | 0.60 |
| fx_StaffShield_Hit | `Weapons_Protector_Shield_Impact_02` | 3.551 | -19.74 | 0.203 | 0.592 | 87.40 | 0.40 |
| fx_StaffShield_Hit | `Weapons_Protector_Shield_Impact_03` | 3.551 | -22.17 | 0.180 | 0.548 | 81.30 | 0.40 |
| fx_StaffShield_Hit | `Weapons_Protector_Shield_Impact_04` | 3.945 | -20.18 | 0.294 | 1.053 | 91.90 | 0.40 |
| fx_StaffShield_Hit | `Weapons_Protector_Shield_Impact_05` | 3.551 | -21.15 | 0.195 | 0.620 | 81.10 | 0.60 |
| vfx_Burning | `UI_Player_FireDamage_Burn_Loop` | 15.000 | -33.03 | 7.434 | 14.329 | 68.90 | 2.60 |
| CM 이전 | `vortex` | 0.350 | -10.72 | 0.187 | 0.286 | 77.57 | 9.91 |
| CM 개선 | `vortex` | 0.520 | -13.23 | 0.163 | 0.299 | 72.21 | 1.18 |
| CM 이전 | `reflection` | 0.250 | -16.40 | 0.016 | 0.076 | 20.55 | 29.15 |
| CM 개선 | `reflection` | 0.480 | -14.64 | 0.057 | 0.187 | 90.77 | 0.45 |
| CM 이전 | `reaping` | 0.800 | -11.71 | 0.294 | 0.545 | 60.53 | 8.18 |
| CM 개선 | `reaping` | 1.000 | -12.82 | 0.349 | 0.609 | 71.40 | 2.93 |
| CM 이전 | `deathward` | 1.200 | -14.21 | 0.131 | 0.553 | 48.89 | 6.49 |
| CM 개선 | `deathward` | 1.360 | -16.76 | 0.120 | 0.445 | 78.40 | 1.23 |
| CM 이전 | `vampiric` | 0.400 | -13.16 | 0.120 | 0.244 | 70.57 | 8.17 |
| CM 개선 | `vampiric` | 0.540 | -13.92 | 0.149 | 0.279 | 76.21 | 2.14 |

비교한 CM 번들의 SHA-256은 다음과 같다.

- 이전 `BDD9819558FD119FB2664A27F05E7F53C8CFCE9572ED18FEED0F335DF82F4D55`
- 개선 `4F3A0511702EB99F07C7F64CFE45C1171919DDF9AB6A91927E94826B247B4E62`

## 포탈, 점멸과 부활

목재와 석재 포탈은 같은 연결음과 접근 루프를 사용한다. 포탈의 `ZSFX` 설정에서 연결은 음량 0.6과 피치 0.9–1.1, 접근 루프는 음량 0.8과 피치 1이다. 표는 이 설정을 적용하기 전의 원본이다. CM에서는 점멸 출발음만 변경했고, 다른 소리는 비교 기준으로 함께 적었다.

| 출처 | 클립 | 길이 | RMS | T50 | T95 | <250 Hz (%) | ≥2 kHz (%) |
|---|---|---:|---:|---:|---:|---:|---:|
| 포탈 연결 | `DarkMagic_DemonAppear5` | 2.266 | -13.43 | 0.505 | 1.573 | 49.0 | 12.2 |
| 포탈 접근 | `DarkMagic_StatueRumble_Loop` | 9.548 | -12.07 | 5.143 | 9.124 | 95.3 | 0.1 |
| Blink 이전 | `blink_departure` | 0.840 | -17.89 | 0.072 | 0.318 | 9.05 | 41.36 |
| Blink 개선 | `blink_departure` | 0.840 | -19.15 | 0.090 | 0.331 | 24.60 | 11.16 |
| Blink | `blink_arrival` | 0.840 | -13.08 | 0.092 | 0.479 | 94.07 | 3.64 |
| Necromancer | `necromancer_channel` | 2.400 | -12.93 | 1.197 | 2.146 | 90.03 | 3.63 |
| Necromancer | `necromancer_raise` | 1.060 | -19.73 | 0.087 | 0.372 | 75.24 | 6.19 |
| Voidcaller | `hum` | 2.000 | -11.54 | 0.965 | 1.846 | 96.78 | 1.04 |
| Voidcaller | `open` | 0.960 | -18.09 | 0.080 | 0.347 | 68.15 | 4.74 |
| Voidcaller | `departure` | 0.670 | -17.48 | 0.347 | 0.458 | 71.75 | 8.79 |
| Voidcaller | `arrival` | 0.870 | -17.07 | 0.083 | 0.329 | 76.12 | 6.58 |
| Voidcaller | `cancel` | 0.500 | -17.20 | 0.079 | 0.234 | 30.62 | 10.67 |

점멸 변경 직전의 번들은 위의 전투 5종 개선본이다. 부활·점멸·공허의 문을 변경한 번들의 SHA-256은 `787E6EA95094417AA93E3F6E5CEEDDEE4C860ACE5C7BD836327D057E8FD7F3AE`이다.

## 전투 효과 3종의 중심음 재조정

| 출처 | 클립 | 길이 | RMS | T50 | T95 | <250 Hz (%) | ≥2 kHz (%) |
|---|---|---:|---:|---:|---:|---:|---:|
| CM 재조정 | `vortex` | 0.850 | -15.22 | 0.206 | 0.432 | 86.28 | 0.26 |
| CM 재조정 | `reflection` | 0.800 | -14.39 | 0.110 | 0.341 | 40.16 | 0.28 |
| CM 재조정 | `deathward` | 1.800 | -16.77 | 0.168 | 0.799 | 60.44 | 0.41 |

가이드의 중심음·잡음 비교에서는 합성기의 저음 맥동, 금속음·화음, 필터를 거친 잡음을 따로 켜고 껐다. 포화와 반사음 처리의 영향을 반영하려고 세 성분을 더하는 여섯 순서에서 각각의 파형 차이를 평균했다. 저음 맥동과 금속음·화음을 합친 신호를 중심음으로 분류했다. 원래 합성을 재현한 파형과 번들에서 꺼낸 16비트 PCM의 표본 차이는 최대 1이었다.

성분별로 해당 버전의 AudioSource 음량을 곱하고, 1회 재생한 표본 제곱합의 전후 비율에 10 log10을 적용했다. 재생 시간이 길어지면 같은 세기라도 에너지가 증가한다. 거리 감쇠, 게임 믹서, 배경음과 사람의 청감은 이 값에 포함되지 않는다.

재조정 직전 번들은 위의 부활·점멸·공허의 문 개선본이다. 재조정한 번들의 SHA-256은 `E54EBB8B8434EABAA5A10A11D1B540CE787692FDFFA3A4758F15B27A9F5AEBE2`이다. 두 번들에서 추출한 14개 음원 중 위 3개만 달라졌다.
