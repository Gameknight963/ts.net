export {};

class Item {
    value = 3;
}

const receivers: any[] = [];
for (let i = 0; i < 1000; i++) receivers.push(new Item(), { value: 5 }, [7]);

function work(): number {
    let total = 0;
    for (let repeat = 0; repeat < 20; repeat++) {
        for (let i = 0; i < receivers.length; i += 3) {
            total += receivers[i]["value"] as number;
            total += receivers[i + 1]["value"] as number;
            total += receivers[i + 2]["0"] as number;
        }
    }
    return total;
}

console.log(work());
