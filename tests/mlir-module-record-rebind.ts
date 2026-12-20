import { changeDefaults } from './mlir-module-record-rebind-defaults.js';
import { Parser } from './mlir-module-record-rebind-parser.js';

const first = new Parser();
changeDefaults({ verbose: true });
const second = new Parser();
console.log(first.mode(), second.mode());
