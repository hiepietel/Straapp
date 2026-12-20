import { defineConfig, loadEnv } from "vite";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";
import pkg from "./package.json" with { type: "json" };

export default defineConfig(({ mode }) => {
  // The build's identity, shown in the footer next to the API's. infra/deploy.sh passes these
  // (ui/Dockerfile build args); without them it is package.json's version and no commit.
  const env = loadEnv(mode, ".", "");
  const orNull = (value: string | undefined) => (value?.trim() ? value.trim() : null);

  return {
    plugins: [react(), tailwindcss()],
    define: {
      __APP_VERSION__: JSON.stringify(orNull(env.APP_VERSION) ?? pkg.version),
      __APP_COMMIT__: JSON.stringify(orNull(env.GIT_COMMIT)),
      __APP_BUILD_TIME__: JSON.stringify(orNull(env.BUILD_TIMESTAMP)),
    },
    server: {
      // The Straapp API (api/, `dotnet run`), proxied so the app can call /api on its own origin
      // without any CORS setup.
      proxy: {
        "/api": "http://localhost:5080",
      },
    },
  };
});
