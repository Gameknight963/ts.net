function missing(assign: boolean): void {
  let parts: string[];
  if (assign) parts = ["present"];
  // @ts-ignore: exercise the runtime check for a read before assignment.
  parts.forEach((part: string): void => { part.length; });
}

missing(false);
