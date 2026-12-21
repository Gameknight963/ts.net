type Options = { enabled: boolean; label: string };

let defaults: Options = { enabled: true, label: "initial" };
console.log(Object.keys(defaults).sort().join(","));
