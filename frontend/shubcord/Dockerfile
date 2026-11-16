# Multi-stage build for React SPA
FROM node:22-alpine AS build
WORKDIR /app

# Install pnpm 9 to match project lockfile
RUN npm install -g pnpm@9

# Copy dependency manifests
COPY frontend/shubcord/package.json frontend/shubcord/pnpm-lock.yaml ./

# Install dependencies
RUN pnpm install --frozen-lockfile

# Copy source files
COPY frontend/shubcord/ ./

# Build production bundle
RUN pnpm run build && touch /app/dist/config.js

# Runtime stage with unprivileged nginx
FROM nginxinc/nginx-unprivileged:alpine AS runtime

# Copy custom nginx configuration
COPY frontend/shubcord/nginx.conf /etc/nginx/conf.d/default.conf

# Copy build artifacts to nginx public directory
COPY --from=build /app/dist /usr/share/nginx/html

EXPOSE 80

CMD ["nginx", "-g", "daemon off;"]
