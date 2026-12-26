/** @jsx render */
/** @jsxFrag group */
import { render, group } from "./factory.js";

function next(n: number): number {
    console.log("next", n);
    return n;
}

function local(): string {
    function render(tag: string, props: null): string {
        return "local " + tag;
    }
    return <p></p>;
}

const attrs: { id: number; title: string } = { id: 8, title: "a" };
const line: string = (
    <>
        <row {...attrs} id={next(1)} hidden aria-label="Q&amp;A">
            Hello &amp; world
            test &#x41; {/* gap */}
            {next(2) ? <row title="<" /> : <row />}
        </row>
        <p>{local()}</p>
    </>
);
console.log(line, attrs.id);
