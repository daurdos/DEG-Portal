FROM node:22-alpine AS build
WORKDIR /src
COPY package*.json ./
RUN npm install --no-audit --no-fund
COPY . .
RUN npm run build

# Caddy: раздаёт сайт, проксирует /api на бэкенд и сам получает HTTPS-сертификат Let's Encrypt
FROM caddy:2-alpine
COPY Caddyfile /etc/caddy/Caddyfile
COPY --from=build /src/dist /srv
