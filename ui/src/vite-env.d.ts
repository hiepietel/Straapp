/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** "true" shows made-up data and needs neither login nor the API. */
  readonly VITE_DEMO?: string;
}

interface ImportMeta {
  readonly env: ImportMetaEnv;
}

/** The UI's version: the APP_VERSION build arg, else package.json's (set in vite.config.ts). */
declare const __APP_VERSION__: string;
/** Short commit hash from the GIT_COMMIT build arg; null when built without it. */
declare const __APP_COMMIT__: string | null;
/** ISO 8601 build time from the BUILD_TIMESTAMP build arg; null when built without it. */
declare const __APP_BUILD_TIME__: string | null;
