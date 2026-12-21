export {};

type Payload = { details: { text: string } };

class Item {
    payload: Payload = { details: { text: "fresh" } };
}

const first = new Item();
const second = new Item();
const shared: Payload = { details: { text: "before" } };
first.payload = shared;
second.payload = shared;
first.payload.details.text = "after";

console.log(first.payload.details.text, second.payload.details.text);
