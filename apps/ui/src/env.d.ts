declare global {
  interface ImportMetaEnv {
    readonly VITE_API_URL: string;
    readonly VITE_SIGNALR_WITH_CREDENTIALS?: string;
  }

  interface ImportMeta {
    readonly env: ImportMetaEnv;
  }
}

export {};
