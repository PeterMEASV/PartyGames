# Build context is the procentGame/ directory:
#   docker build -t quick-procent --build-arg VITE_API_URL=https://quick-procent-api.fly.dev procentGame

# --- build ------------------------------------------------------------
FROM node:24-alpine AS build
WORKDIR /app

COPY package.json package-lock.json ./
RUN npm ci

COPY . .

# Vite inlines VITE_* variables at build time, so the API address has to be known here,
# not at container start. Pass it with --build-arg (fly.toml does this under [build.args]).
ARG VITE_API_URL
ENV VITE_API_URL=$VITE_API_URL
RUN npm run build

# --- serve ------------------------------------------------------------
FROM nginx:1.27-alpine AS runtime
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 8080
