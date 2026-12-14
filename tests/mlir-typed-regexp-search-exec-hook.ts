export {};

const pattern = /a/;
const exec = RegExp.prototype.exec;
try {
    RegExp.prototype.exec = () => null;
    console.log("ba".search(pattern));
} finally {
    RegExp.prototype.exec = exec;
}
