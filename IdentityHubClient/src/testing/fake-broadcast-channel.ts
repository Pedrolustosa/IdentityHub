export class FakeBroadcastChannel {
  private static readonly open = new Set<FakeBroadcastChannel>();

  onmessage: ((event: MessageEvent) => void) | null = null;
  readonly posted: unknown[] = [];

  constructor(readonly name: string) {
    FakeBroadcastChannel.open.add(this);
  }

  static reset(): void {
    FakeBroadcastChannel.open.clear();
  }

  static fromAnotherTab(name: string, data: unknown): void {
    for (const channel of FakeBroadcastChannel.open) {
      if (channel.name === name) {
        channel.onmessage?.({ data } as MessageEvent);
      }
    }
  }

  static postedOn(name: string): unknown[] {
    return [...FakeBroadcastChannel.open]
      .filter((channel) => channel.name === name)
      .flatMap((channel) => channel.posted);
  }

  postMessage(data: unknown): void {
    this.posted.push(structuredClone(data));
  }

  close(): void {
    FakeBroadcastChannel.open.delete(this);
  }
}
