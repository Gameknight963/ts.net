export {};
function hasLine(error: Error, line: number): boolean {
    return (error.stack ?? "").replace(/:line (\d+)/g, ":$1").includes("stack-location-initializers.ts:" + line);
}
function defaultValue(value: unknown = new Array(-1)): unknown { return value; }
try { defaultValue(); } catch (error) { console.log("default", hasLine(error as Error, 5)); }
class Broken {
    value = new Array(-1);
}
try { new Broken(); } catch (error) { console.log("field", hasLine(error as Error, 8)); }
function nested(): Error {
    if (true) {
        const discarded = new Error("nested");
        console.log("nested", hasLine(discarded, 13));
    }
    return new Error("after nested");
}
console.log("restored", hasLine(nested(), 16));
