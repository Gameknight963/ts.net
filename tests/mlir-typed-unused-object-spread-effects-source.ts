const getter = {
    get value(): number {
        console.log("read original getter");
        return 1;
    },
};
const first = { ...getter };

const data = { value: 1 };
installGetter();
const second = { ...data };

function installGetter(): void {
    Object.defineProperty(data, "value", {
        get() {
            console.log("read installed getter");
            return 2;
        },
    });
}
export const unused = { first, second };

export function answer(): number {
    return 42;
}
