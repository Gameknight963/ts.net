import { NamedItem, Item, Bundle } from "dotnet:Example";

const item: Item = new Item(5, { Name: Item.Caption(), Rank: Item.Score(), Count: 9 });
console.log(item.Name, item.Rank, item.Size, item.Count, NamedItem.Trace);
item.Rank++;
const other: Item = new Item();
const edited: Item = new Item({ Size: 6 });
console.log(item.Rank, other.Name, other.Rank, edited.Size);
const first: Bundle = new Bundle(1, 2);
const second: Bundle = new Bundle(1, 2, { Count: 10 });
console.log(first.Count, second.Count);
