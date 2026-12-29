interface Window {
  Alpine?: Alpine.Alpine;
  noteValutAdminTable?: {
    order: (request: unknown) => unknown;
  };
  noteValutAdmin?: {
    ask: (message: string) => boolean;
    copy: (value: string) => Promise<boolean>;
    prefs: {
      read: (key: string) => string | null;
      write: (key: string, value: string) => void;
    };
    boot: () => void;
  };
}
