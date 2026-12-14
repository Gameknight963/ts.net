export {};

const pattern = /a/y;
Object.defineProperty(pattern, "lastIndex", { writable: false });
try {
    console.log("a".search(pattern));
} catch (error) {
    console.log((error as Error).name);
}
