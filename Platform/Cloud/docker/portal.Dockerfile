# SvelteKit portal (adapter-node). Build context: Platform/Frontplane. APP selects the app folder (Vnti.Web.Traveller, Vnti.Web.Government or Vnti.Web.Operator).
FROM node:22-alpine
ARG APP
WORKDIR /src
COPY package.json ./
COPY packages packages
COPY ${APP} ${APP}
RUN npm install --no-audit --no-fund && npm run build -w "${APP}"
ENV NODE_ENV=production PORT=3000 APP=${APP}
EXPOSE 3000
# Numeric (the image's node user), so Kubernetes runAsNonRoot can verify it.
USER 1000
CMD ["sh", "-c", "node $APP/build"]
