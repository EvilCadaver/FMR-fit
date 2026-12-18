# FMR + FMAR line-shape fit for a bulk metallic single crystal on a CPW

Implementation spec. Everything needed to code the model is in this file.

## 1. Task

Implement a fit function for field-swept, field-modulated microwave absorption spectra of a
bulk metallic ferromagnet (10M Ni-Mn-Ga single crystal) lying on a coplanar waveguide (CPW).
One sweep at fixed frequency contains a ferromagnetic resonance (FMR, absorption maximum) and
a ferromagnetic antiresonance (FMAR, absorption minimum at lower field). Both come from one
complex function, the effective permeability, and must be fitted together as one curve.

Deliverables:

1. `mu_eff(H, f, ...)`: complex effective permeability.
2. `R(H, f, ...)`: normalised surface resistance (absorption).
3. `dR_dH(H, f, ...)`: its analytic field derivative.
4. `S(H, f, ...)`: the measured signal model (derivative + background).
5. A single-sweep fit and a global fit over many sweeps (frequencies, two configurations).
6. Unit tests reproducing the reference values in section 8.

## 2. Units and conventions

- Gaussian (CGS) units. Fields in **kOe**, frequency in **GHz**.
- `J = 4*pi*M_s` in **kG** (saturation polarisation). Numerically kOe and kG add directly.
- `H_K = 2*K_u/M_s` in kOe (uniaxial anisotropy field, easy axis c).
- Gyromagnetic ratio: `gamma/2pi = 1.39962 * g` GHz/kOe (2.79924 for g = 2).
- `Omega = f / (1.39962 * g)` in kOe.
- Time dependence `exp(+i*omega*t)`. With it, Gilbert damping enters every stiffness field
  as `H -> H + i*alpha*Omega` (positive imaginary part).
- Complex square root: always take the branch with **non-negative real part**.

## 3. Geometry

Sample: cuboid 8.13 x 2.71 x 2.06 mm, flat on the CPW. Axes fixed to the sample:
x along 8.13 mm (easy axis c), y along 2.71 mm, z along 2.06 mm (CPW normal).

| Config | DC field H | Easy axis c | Demag factor N (fixed) |
|---|---|---|---|
| `B` | along x (H parallel to c) | x | `N_x = 0.101` |
| `A` | along y (H perpendicular to c) | x | `N_y = 0.282` (trace 1.5 mm from sample end; 0.309 if centred) |

N is the *local static* demagnetising factor under the trace. It is an input, never a fit
parameter. The microwave field penetrates only a skin depth (µm), so the *dynamic*
demagnetising factors are those of a surface layer: 0 in plane, 1 out of plane. That is
already built into the formulas below.

## 4. Model

### 4.1 Stiffness fields (saturated state)

Internal static field: `H0 = H - N*J`.

| Config | `H_a` (in-plane) | `H_b` (out-of-plane) | valid for |
|---|---|---|---|
| `B` | `H0 + H_K` | `H0 + H_K` | `H >= N_x*J` |
| `A` | `H0 - H_K` | `H0` | `H >= H_s = H_K + N_y*J` |

### 4.2 Effective permeability

```
a   = H_a + i*alpha*Omega
b   = H_b + J + i*alpha*Omega
num = (a + J) * b - Omega^2
den =  a      * b - Omega^2
mu_eff = num / den
```

- `den -> 0`: FMR,  `Omega^2 = H_a (H_b + J)`.
- `num -> 0`: FMAR, `Omega^2 = (H_a + J)(H_b + J)`.

### 4.3 Absorption and its derivative

```
z      = sqrt(i * mu_eff)            # branch with Re(z) >= 0
R      = Re[ exp(-i*phi) * z ]
```

`phi` (radians) is a microwave mixing angle between absorptive and dispersive response
(cable/connector reflections). `phi = 0` is pure absorption. Far from resonance
`mu_eff -> 1` and `R -> cos(phi - pi/4)`.

Analytic derivative (both stiffness fields have slope 1 in H):

```
dnum   = (a + J) + b
dden   =  a + b
dmu    = (dnum*den - num*dden) / den^2
dR_dH  = Re[ exp(-i*phi) * i * dmu / (2*z) ]
```

### 4.4 Signal model

Lock-in detection with field modulation measures the field derivative:

```
S(H) = A * dR_dH(H) + B + C*H
```

Valid when the modulation amplitude is much smaller than the line width. If it is not,
replace `dR_dH` by `[R(H + h_m) - R(H - h_m)] / (2*h_m)` with `h_m` the modulation amplitude.

### 4.5 Closed-form line positions (for initial guesses and tests, alpha -> 0)

```
Config A:  H_FMR  = N_y*J + 0.5*( H_K -   J + sqrt((H_K + J)^2 + 4*Omega^2) )
           H_FMAR = N_y*J + 0.5*( H_K - 2*J + sqrt( H_K^2      + 4*Omega^2) )   if >= H_s

Config B:  H_FMR  = N_x*J - H_K - J/2 + sqrt(J^2/4 + Omega^2)                   if H0 >= 0
           H_FMAR = N_x*J - H_K - J + Omega                                      if H0 >= 0
```

With damping the absorption minimum sits slightly below the `num = 0` field
(about 0.1 kOe for alpha = 0.02), so never fit the FMAR by its apparent minimum alone.

### 4.6 Optional: config A below saturation (domain state)

Less certain than the rest (the wall-coupling factor `kappa` is a rough model). Implement
behind a flag. For `H < H_s`, with `sin(psi) = H/H_s`:

```
H_a = (H_K + kappa*J) * cos^2(psi)
H_b = H_K
p   = sin^2(psi)                      # fraction of the CPW field that drives the mode
a   = H_a + i*alpha*Omega
b   = H_b + J + i*alpha*Omega
mu_eff = ( (a + p*J) * b - Omega^2 ) / ( a * b - Omega^2 )
```

`H_a` now depends on H non-linearly, so use a numerical derivative for `dR_dH` here.
`kappa` in [0, 1]; `kappa = 0` means no mode splitting.

## 5. Parameters

| Name | Meaning | Unit | Typical | Bounds | Scope in global fit |
|---|---|---|---|---|---|
| `HK` | anisotropy field | kOe | 7.2 | 3 to 12 | shared (all sweeps) |
| `J` | 4 pi M_s | kG | 6.0 | 3 to 9 | shared |
| `g` | g factor | 1 | 2.0 | 1.9 to 2.3 | shared |
| `alpha` | Gilbert damping | 1 | 0.02 | 1e-4 to 0.3 | shared (or per config) |
| `phi` | mixing angle | rad | 0 | -pi/2 to pi/2 | per sweep |
| `A` | amplitude | signal units | data scale | free, either sign | per sweep |
| `B` | offset | signal units | 0 | free | per sweep |
| `C` | background slope | signal/kOe | 0 | free | per sweep |
| `N` | local demag factor | 1 | 0.282 / 0.101 | fixed | fixed per config |
| `cfg` | "A" or "B" | | | fixed | fixed per sweep |
| `f` | frequency | GHz | 20 to 50 | fixed | fixed per sweep |

## 6. Fitting procedure

1. **Per sweep, linear part first.** For given non-linear parameters, `A`, `B`, `C` are
   linear: solve them by linear least squares inside the residual function (variable
   projection). This removes three parameters per sweep from the non-linear search.
2. **Initial guesses.** Positions from section 4.5 with the typical values; `phi = 0`;
   `alpha` from the FMR peak-to-peak width `dH_pp`: `alpha ~ sqrt(3)/2 * dH_pp / Omega`
   (config B or the high-field branch of A).
3. **Single-sweep fit** with `HK, J, g` fixed to check the shape, then free `alpha, phi`.
4. **Global fit**: all sweeps of both configurations, shared `HK, J, g, alpha`, per-sweep
   `phi` (and `A, B, C` by projection). Weight each sweep by its noise level, estimated
   from a field range far from both features.
5. **Fit range.** Config A: only points with `H > H_s + 0.3 kOe` unless section 4.6 is on.
   Config B: only `H > N_x*J + 0.2 kOe`.
6. **Report** parameter values, standard errors, correlation matrix (expect strong
   `HK`–`J` correlation if only one configuration is fitted), and residual plots per sweep.
7. **Derived quantity:** `K_u [J/m^3] = 1e5 * HK[kOe] * J[kG] / (8*pi)`.

## 7. Reference implementation (Python, verified)

```python
import numpy as np
GAMMA_PER_G = 1.39962  # GHz/kOe per unit g

def stiffness(H, cfg, HK, J, N):
    H0 = H - N*J
    if cfg == "B":
        return H0 + HK, H0 + HK
    if cfg == "A":
        return H0 - HK, H0
    raise ValueError(cfg)

def mu_eff(H, f, cfg, HK, J, g, alpha, N):
    Om = f/(GAMMA_PER_G*g)
    Ha, Hb = stiffness(np.asarray(H, float), cfg, HK, J, N)
    a = Ha + 1j*alpha*Om
    b = Hb + J + 1j*alpha*Om
    num = (a + J)*b - Om**2
    den = a*b - Om**2
    return num/den, num, den, a, b

def R(H, f, cfg, HK, J, g, alpha, N, phi=0.0):
    mu = mu_eff(H, f, cfg, HK, J, g, alpha, N)[0]
    z = np.sqrt(1j*mu)
    z = np.where(z.real < 0, -z, z)
    return (np.exp(-1j*phi)*z).real

def dR_dH(H, f, cfg, HK, J, g, alpha, N, phi=0.0):
    mu, num, den, a, b = mu_eff(H, f, cfg, HK, J, g, alpha, N)
    dnum = (a + J) + b
    dden = a + b
    dmu = (dnum*den - num*dden)/den**2
    z = np.sqrt(1j*mu)
    z = np.where(z.real < 0, -z, z)
    return (np.exp(-1j*phi)*1j*dmu/(2*z)).real

def S(H, f, cfg, HK, J, g, alpha, N, phi, A, B, C):
    return A*dR_dH(H, f, cfg, HK, J, g, alpha, N, phi) + B + C*H
```

## 8. Test values

Parameters: `HK = 7.2`, `J = 6.0`, `g = 2.0`, `alpha = 0.02`, `f = 50 GHz`.
Tolerance: 1e-4 absolute on `R` and `dR_dH`.

**Config A, `N = 0.282`**

| H (kOe) | mu_eff | R (phi=0) | dR/dH (phi=0) | dR/dH (phi=30 deg) |
|---|---|---|---|---|
| 12.00 | +0.63602 − 0.01739i | 0.57168 | −0.01965 | −0.02868 |
| 16.00 | +0.30591 − 0.05114i | 0.42503 | −0.06944 | −0.11420 |
| 17.50 | +0.01271 − 0.09791i | 0.31357 | +0.05220 | −0.17126 |
| 19.00 | −0.63616 − 0.25933i | 0.68787 | +0.34160 | +0.15887 |
| 21.00 | −4.58986 − 6.02869i | 2.60823 | +2.83321 | +3.03838 |
| 21.33 | +0.91410 − 11.30715i | 3.36535 | +0.30345 | +2.60705 |
| 22.00 | +5.76237 − 2.52914i | 2.10025 | −1.41094 | −1.22702 |
| 25.00 | +2.13864 − 0.10679i | 1.06021 | −0.08332 | −0.10170 |

R maximum at 21.345 kOe (R = 3.3677); R minimum at 17.414 kOe (R = 0.3114).
Closed-form positions (alpha -> 0): FMR 21.33 kOe, FMAR 17.51 kOe.

**Config B, `N = 0.101`**

| H (kOe) | mu_eff | R (phi=0) | dR/dH (phi=0) | dR/dH (phi=30 deg) |
|---|---|---|---|---|
| 2.00 | +0.54937 − 0.03033i | 0.53877 | −0.03475 | −0.05282 |
| 4.00 | +0.30978 − 0.06170i | 0.43449 | −0.07791 | −0.13368 |
| 5.27 | +0.01219 − 0.11781i | 0.34369 | +0.07910 | −0.16773 |
| 7.00 | −1.11040 − 0.51431i | 0.93221 | +0.55779 | +0.31560 |
| 8.40 | −1.84930 − 8.82391i | 2.98660 | +2.09911 | +3.58614 |
| 8.52 | +1.11921 − 9.78910i | 3.13384 | +0.20363 | +2.35610 |
| 9.00 | +5.75136 − 3.47288i | 2.25737 | −1.83032 | −1.38163 |
| 12.00 | +2.05690 − 0.10254i | 1.03971 | −0.08214 | −0.09965 |

R maximum at 8.531 kOe (R = 3.1350); R minimum at 5.152 kOe (R = 0.3392).
Closed-form positions (alpha -> 0): FMR 8.52 kOe, FMAR 5.27 kOe.

**Other checks**

- Analytic `dR_dH` agrees with a central difference (step 1e-5 kOe) to better than 1e-8.
- `R -> 0.7071 = cos(pi/4)` for `H -> infinity` at `phi = 0` (0.7182 at H = 200 kOe, config A).
- Round trip: generate `S(H)` with known parameters plus noise, fit, recover
  `HK, J, g, alpha, phi` within the reported errors.

## 9. Assumptions and limits

- Normal skin effect; exchange-conductivity effects neglected (fine at room temperature).
- Single variant, uniaxial anisotropy only; c exactly along x. A misalignment of a few
  degrees shifts config-A lines and is not modelled.
- Uniform internal field under the trace. In reality N varies by about ±0.03 along the
  trace, which adds inhomogeneous broadening. If fits are poor in the wings, convolve `R`
  with a narrow Gaussian in H (width as an extra shared parameter) before differentiating.
- The lock-in phase (X/Y) is unrelated to `phi`. Fit the X channel after phasing, or rotate
  X and Y to a common phase per sweep before fitting.
