export {};

function mutate(path: (string | number)[]): void {
    path[0] = "changed";
    console.log(path[0]);
}

mutate(["a", 2]);
