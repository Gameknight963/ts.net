import { defaults, type Options } from './mlir-module-record-rebind-defaults.js';

export class Parser {
    private options: Options;
    constructor(options?: Options) { this.options = options || defaults; }
    mode(): boolean { return this.options.verbose; }
}
