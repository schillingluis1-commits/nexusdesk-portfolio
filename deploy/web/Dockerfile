# The public entry point: Caddy serves the Angular app, forwards /api and /health to the API container and gets
# HTTPS certificates by itself (Let's Encrypt for a real domain, a local certificate for "localhost").
# Build from the repository root:  docker build -f deploy/web/Dockerfile .

# ---- Build the Angular app ----------------------------------------------------
FROM node:24-alpine AS build
WORKDIR /app
COPY src/frontend/package.json src/frontend/package-lock.json ./
RUN npm ci
COPY src/frontend/ ./
RUN npm run build

# ---- Web server -------------------------------------------------------------
FROM caddy:2-alpine
COPY deploy/web/Caddyfile /etc/caddy/Caddyfile
COPY --from=build /app/dist/nexusdesk/browser /srv
