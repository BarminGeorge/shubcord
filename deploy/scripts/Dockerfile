FROM python:3.12-alpine
RUN apk add --no-cache bash curl
WORKDIR /repo/deploy/scripts
COPY idp-lib.sh idp-setup.sh idp-github.sh idp-actions.sh idp-compose.sh ./
ENTRYPOINT ["bash", "idp-compose.sh"]
