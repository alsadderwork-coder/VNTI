# SvelteKit portal (adapter-node). Build context: Platform/Frontplane. APP selects the app folder (Vnti.Web.Traveller or Vnti.Web.Government).
FROM node:22-alpine
ARG APP
WORKDIR /src
COPY package.json ./
COPY packages packages
COPY ${APP} ${APP}
RUN npm install --no-audit --no-fund && npm run build -w "${APP}"
ENV NODE_ENV=production PORT=3000 APP=${APP}
EXPOSE 3000
USER node
CMD ["sh", "-c", "node $APP/build"]
