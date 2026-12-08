FROM node:24-alpine AS build
WORKDIR /src
RUN npm install --global pnpm@11.25.0
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml ./
COPY apps/admin-web/package.json apps/admin-web/
COPY packages/ui/package.json packages/ui/
RUN pnpm install --frozen-lockfile
COPY apps/admin-web apps/admin-web
COPY packages/ui packages/ui
RUN pnpm --dir apps/admin-web build
FROM nginx:stable-alpine
COPY infrastructure/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /src/apps/admin-web/dist /usr/share/nginx/html
EXPOSE 80
