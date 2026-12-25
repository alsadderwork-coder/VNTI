# SvelteKit portal (adapter-node). Build context: Platform/Frontplane. APP selects the app folder (Vnti.Web.Traveller, Vnti.Web.Government or Vnti.Web.Operator).
# Needs BuildKit (the default builder of Docker and Compose v2) for the cache mount.
FROM node:22-alpine
WORKDIR /src
# Packages first, exactly as package-lock.json lists them. This layer is the same for the three portals and is built
# again only when a package.json or the lock file changes. A new workspace needs its package.json here.
COPY package.json package-lock.json ./
COPY packages/bff/package.json packages/bff/
COPY packages/ui/package.json packages/ui/
COPY Vnti.Web.Government/package.json Vnti.Web.Government/
COPY Vnti.Web.Operator/package.json Vnti.Web.Operator/
COPY Vnti.Web.Traveller/package.json Vnti.Web.Traveller/
RUN --mount=type=cache,id=vnti-npm,target=/root/.npm npm ci --no-audit --no-fund
COPY packages packages
ARG APP
COPY ${APP} ${APP}
RUN npm run build -w "${APP}"
ENV NODE_ENV=production PORT=3000 APP=${APP}
EXPOSE 3000
# Numeric (the image's node user), so Kubernetes runAsNonRoot can verify it.
USER 1000
CMD ["sh", "-c", "node $APP/build"]
