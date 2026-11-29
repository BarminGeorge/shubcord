interface ShubcordRuntimeConfig {
  authority?: string;
  clientId?: string;
  projectId?: string;
  githubIdpId?: string;
}

declare global {
  interface Window {
    SHUBCORD_CONFIG?: ShubcordRuntimeConfig;
  }
}

const RUNTIME_MODE = import.meta.env.VITE_APP_RUNTIME_MODE;
const runtimeConfig = typeof window === 'undefined' ? {} : (window.SHUBCORD_CONFIG ?? {});

function readEnv(value: string | undefined): string {
  return value ?? '';
}

export const env = {
  API_URL: import.meta.env.VITE_APP_API_URL as string,
  IS_PROD_RUNTIME: RUNTIME_MODE === 'production',
  IS_DEV_RUNTIME: RUNTIME_MODE === 'development',
  AUTH_AUTHORITY:
    runtimeConfig.authority ??
    readEnv(import.meta.env.VITE_APP_AUTH_AUTHORITY as string | undefined),
  AUTH_CLIENT_ID:
    runtimeConfig.clientId ??
    readEnv(import.meta.env.VITE_APP_AUTH_CLIENT_ID as string | undefined),
  AUTH_PROJECT_ID:
    runtimeConfig.projectId ??
    readEnv(import.meta.env.VITE_APP_AUTH_PROJECT_ID as string | undefined),
  AUTH_GITHUB_IDP_ID:
    runtimeConfig.githubIdpId ??
    readEnv(import.meta.env.VITE_APP_AUTH_GITHUB_IDP_ID as string | undefined),
};
