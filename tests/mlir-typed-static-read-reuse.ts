export {};

function readBeforeInitialization(): number {
    return late[0];
}

try {
    console.log(readBeforeInitialization());
} catch {
    console.log("early read");
}

const late = new Uint16Array(3);
late[0] = 2;
late[1] = 5;
late[2] = 7;

function sum(): number {
    let total = 0;
    for (let pass = 0; pass < 3; pass++) {
        for (let index = 0; index < late.length; index++) {
            total += late[index];
        }
    }
    return total;
}

let changing = 4;
function changeAndRead(): number {
    const before = changing;
    changing += 3;
    return before + changing;
}

console.log(sum(), changeAndRead(), changeAndRead());
