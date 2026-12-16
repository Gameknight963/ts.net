export {};

const bytes = new Uint8Array([0, 127, 128, 233, 255]);
const text = String.fromCharCode(...bytes);
console.log(text.length, text.charCodeAt(0), text.charCodeAt(2), text.charCodeAt(4));

function viewOffset(): number {
    console.log("view offset");
    return 1;
}

const view = bytes.subarray(viewOffset(), 4);
const viewText = String.fromCharCode(...view);
console.log(viewText.length, viewText.charCodeAt(0), viewText.charCodeAt(1), viewText.charCodeAt(2));
console.log(String.fromCharCode(...bytes.subarray(5)).length);
