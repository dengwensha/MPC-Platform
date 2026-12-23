# MPC-UI-04-A03-S02B — Independent conical trim/topology oracle [NEW BUILD]

Date: 2026-12-23. Start/Reviewed: 455e0037d68525e31b8a98b3c62672c958f4ee8a.
Branch: feature/MPC-UI-04-A03-conical-geometry-verification (#181 draft).
S02A exact-head Renderer 51316438397, Mesh Transport 51316438178,
Full 51316438166: success; 171/171 isolated cases. Four continuous normal
certificates (45/5 deg, world/large-translation); minimum certified dots
0.94158171539 and 0.93998296625 or better, above cos(20 deg).
#182 frozen review candidate remains 96a08572.

## Gate and deliberately bounded proof

Residual and normal proof do not establish trim coverage or body topology.
First reference is a closed positive-nappe quarter frustum (V01). Select
the narrow independently provable paired-ring family: arbitrary qualified
segment count <=1024, two lateral triangles per interval (either diagonal),
one fan per planar quarter cap and two radial quads (either diagonal).
No producer code/STEP fixture assumed; a broader unstructured triangulation
requires another proof. The oracle rejects even a geometrically valid mesh
outside this topology rather than broadening admission silently.

World point welding is exact (audit only). Check opposing double edge
incidence, used welded vertices, all five roles, global Euler V-E+F=2,
and distinct triangles. Independently check axis/seam frame, sector,
r(h)=h*tan(alpha), both positive heights, azimuth order, paired rings
and unique cap centers. Only exact expected oriented incidence sets are
consumed, in every interval, with both permitted diagonals. In the
azimuth/height chart the disjoint ordered intervals cover the quarter
domain once; each interval has exactly its two triangles. Cap fans cover
the ordered inscribed convex quarter-disk polygons once; radial quads
cover their convex trims once. Global edges are shared in opposite
directions; no additional/missing triangles permitted. This explicit
layout constraint provides stronger no-overlap/no-omission proof than area
alone; it is not a general intersection or arbitrary chart theorem.
The geometry comparisons remain bounded numeric (coordinate and azimuth
1e-8, area relative reserve 1e-7), no snap, no near-point weld or repair.
This is a trim/layout certificate, not continuous supporting-surface
or facet-normal certification (S01/S02A separate).

Independently derive developed polar chart s=h/cos(alpha), psi=phi*sin(alpha);
actual oriented triangle areas in that chart compared with the inscribed
polygon area 0.5*(s1^2-s0^2)*sum(sin(deltaPsi)). True lateral area replaces
the sine sum with total developed sector angle. Cap polygon areas use
0.5*r^2*sum(sin(deltaPhi)), versus true quarter disk pi*r^2/4; radial areas
are analytic trapezoids. Boundary chord midpoint sag is checked for both
rings, consuming numeric reserve inside the supplied chord. The curved
area deficit is a known sector/chord difference, not a missing-patch
allowance. Chart polygon area is not physical mesh area or volume.

## Acceptance

Four independent analytic meshes (45/5 deg, world/900000 mm oblique,
4/8 segments, both diagonal choices). Check five chart areas, analytic
areas and boundary edge counts per case. Negatives: out-of-sector/height,
equal-area swapped radial roles, missing/repeated/reversed triangles,
near-coincident unwelded seam, disconnected closed component, too-tight
chord, mismatched ring azimuth, swapped caps, wrong center and frame.
Eleven new isolated cases -> 182 total, twenty required face records.
Prior gates unchanged. No producer/Worker/Viewer/STEP admission change.
V02 actual STEP reference import remains the next gate. Product HOLD;
no local .NET or physical validation performed; exact-head CI pending.

## Owner decision — PV03 gate (2026-12-23)

After bounded conical proof, STEP reference, producer and Worker–Viewer
integration plus independent review/authorized foundation closure, run
PV03 on owner's existing Intel HD 620 computer before any torus development.
Cover actual admitted STEP geometry (legacy gates, cylinder/sphere, cone
including explicit 5-degree draft), selected minimum machinable radius,
mesh visibility, view interaction, face selection, GPU/RAM/Worker usage,
and visual-versus-analytic evidence. R2/R5 analytic-only fixtures are not
silently promoted to STEP admission; test only what has been delivered
and record unsupported cases. No claim of physical evidence before run.
PV03 PASS is mandatory before torus. More complex real parts/stronger
workstation capacity follow separately. No main or foundation merge.
