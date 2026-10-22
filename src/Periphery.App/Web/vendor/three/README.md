three.js r169 (npm `three@0.169.0`, MIT, see LICENSE): `build/three.module.min.js`, plus three addons
from `examples/jsm/` with their `from 'three'` imports rewritten to the relative build path, because the
page's Content-Security-Policy blocks the inline import map that would otherwise resolve `three`.
