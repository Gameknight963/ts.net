export {};

const pattern = /a/;
const search = String.prototype.search;
try {
    String.prototype.search = () => 31;
    console.log("ba".search(pattern));
} finally {
    String.prototype.search = search;
}
