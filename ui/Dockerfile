# Straapp web app. Build from the ui/ folder:  docker build -t straapp-ui ui
# infra/deploy.sh adds the version:  --build-arg APP_VERSION=1.2.3 --build-arg GIT_COMMIT=abc1234
#   --build-arg BUILD_TIMESTAMP=2026-01-01T00:00:00Z   (without them the footer shows package.json's version)

# ---- build ----
FROM node:22-alpine AS build
WORKDIR /src

COPY package.json package-lock.json ./
RUN npm ci

COPY . .
# After npm ci and the sources, so a new version doesn't invalidate the dependency layer.
# Build args are environment variables in RUN; vite.config.ts reads them into the footer.
ARG APP_VERSION=
ARG GIT_COMMIT=
ARG BUILD_TIMESTAMP=
RUN npm run build

# ---- serve ----
# Unprivileged nginx: runs as a non-root user and listens on 8080.
FROM nginxinc/nginx-unprivileged:1.29-alpine

ARG APP_VERSION=
ARG GIT_COMMIT=
ARG BUILD_TIMESTAMP=
LABEL org.opencontainers.image.title="straapp-ui" \
      org.opencontainers.image.version="${APP_VERSION}" \
      org.opencontainers.image.revision="${GIT_COMMIT}" \
      org.opencontainers.image.created="${BUILD_TIMESTAMP}"

# The official image renders /etc/nginx/templates/*.template with the environment on start.
COPY nginx/default.conf.template /etc/nginx/templates/default.conf.template
COPY --from=build /src/dist /usr/share/nginx/html

# Where /api goes: the API's service name in Docker Compose; Kubernetes overrides it.
ENV API_UPSTREAM=http://api:8080
EXPOSE 8080
