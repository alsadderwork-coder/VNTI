# SvelteKit portal (adapter-node). Build context: Platform/Frontplane. APP selects the app folder.
FROM node:22-alpine
ARG APP
WORKDIR /src
COPY package.json ./
COPY packages packages
COPY apps/${APP} apps/${APP}
RUN npm install --no-audit --no-fund && npm run build -w "apps/${APP}"
ENV NODE_ENV=production PORT=3000 APP=${APP}
EXPOSE 3000
USER node
CMD ["sh", "-c", "node apps/$APP/build"]
