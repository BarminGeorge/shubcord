interface TypingIndicators {
  add: (userId: string, expiresAt: number) => void;
  remove: (userId: string) => void;
  clear: () => void;
}

export function createTypingIndicators(onChange: (userIds: string[]) => void): TypingIndicators {
  const expiryByUser = new Map<string, number>();
  let timer: ReturnType<typeof setTimeout> | undefined;

  function publish(): void {
    clearTimeout(timer);
    const now = Date.now();
    let nextExpiry = Infinity;
    for (const [userId, expiresAt] of expiryByUser) {
      if (expiresAt <= now) {
        expiryByUser.delete(userId);
      } else {
        nextExpiry = Math.min(nextExpiry, expiresAt);
      }
    }
    onChange([...expiryByUser.keys()]);
    if (Number.isFinite(nextExpiry)) {
      timer = setTimeout(publish, nextExpiry - now);
    }
  }

  return {
    add(userId, expiresAt): void {
      if (Number.isFinite(expiresAt) && expiresAt > Date.now()) {
        expiryByUser.set(userId, Math.max(expiresAt, expiryByUser.get(userId) ?? 0));
        publish();
      }
    },
    remove(userId): void {
      if (expiryByUser.delete(userId)) {
        publish();
      }
    },
    clear(): void {
      expiryByUser.clear();
      publish();
    },
  };
}
