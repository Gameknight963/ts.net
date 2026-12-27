import { ConfigureAwait } from "dotnet:System.Threading.Tasks.TaskAsyncEnumerableExtensions";
import { Task, Task_1 as ResultTask, ValueTask, ValueTask_1 as ResultValueTask } from "dotnet:System.Threading.Tasks";
import { CancellationToken } from "dotnet:System.Threading";
import { Action, IAsyncDisposable } from "dotnet:System";
import type { int } from "dotnet";

/** @dotnet Jobs.Api */
export function delay(ms: int, token: CancellationToken): Task {
    return Task.Delay(ms, token);
}

/** @dotnet Jobs.Api */
export function dispose(value: IAsyncDisposable): ValueTask {
    return value.DisposeAsync();
}

/** @dotnet Jobs.Api */
export function task(value: int): ResultTask<int> {
    return Task.FromResult<int>(value);
}

/** @dotnet Jobs.Api */
export function convert(value: ResultValueTask<int>): ResultTask<int> {
    return value.AsTask();
}

/** @dotnet Jobs.Api */
export function read(value: ResultTask<int>): int {
    return value.GetAwaiter().GetResult();
}

/** @dotnet Jobs.Api */
export function onReady(value: ResultTask<int>, continuation: Action): void {
    value.GetAwaiter().OnCompleted(continuation);
}

/** @dotnet Jobs.AsyncOwner */
export class AsyncOwner implements IAsyncDisposable {
    Closed: boolean = false;
    DisposeAsync(): ValueTask {
        this.Closed = true;
        return ValueTask.CompletedTask;
    }
}

const owner: AsyncOwner = new AsyncOwner();
const pending: ValueTask = dispose(owner);
const another: AsyncOwner = new AsyncOwner();
another.ConfigureAwait(false).DisposeAsync().GetAwaiter().GetResult();
console.log(read(task(42)), pending.IsCompletedSuccessfully, owner.Closed, another.Closed);
