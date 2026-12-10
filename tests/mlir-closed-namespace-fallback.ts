import { exportedOptions, earlyCall, inheritedSetter, updatedScore } from "./mlir-closed-namespace/fallback.js";

console.log(earlyCall, inheritedSetter, updatedScore(), exportedOptions.DEFAULT.score);
