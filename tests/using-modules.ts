/// <reference lib="esnext.disposable" />
import "./using-null.js";
import {closed, readClosed} from "./using-module-helper.js";
console.log("importer", closed, readClosed());
using empty = null, held = {[Symbol.dispose]() {console.log("entry closed");}};
console.log("empty", empty);
console.log("entry body");
