ENV ?= stage
COMPOSE = docker compose --env-file deploy/.env
IDP_HOST = $(if $(filter stage,$(ENV)),auth.stage.shubcord.localhost,auth.shubcord.localhost)

include deploy/scripts/windows-bash.sh

.PHONY: up cluster deploy open logs idp down destroy sync-env compose compose-up compose-down compose-logs docker-build

# Docker Compose (single command local cluster)
compose: compose-up

compose-up:
	$(COMPOSE) up --build -d --wait

compose-down:
	$(COMPOSE) down

compose-logs:
	$(COMPOSE) logs -f

docker-build:
	docker build -t ghcr.io/barmingeorge/shubcord-app:latest -f backend/shubcord/Dockerfile .
	docker build -t ghcr.io/barmingeorge/shubcord-web:latest -f frontend/shubcord/Dockerfile .

# Minikube cluster
up: cluster deploy

cluster:
	minikube start --cpus=4 --memory=6g --cni=calico
	deploy/scripts/cluster.sh

deploy:
	deploy/scripts/secrets.sh $(ENV)
	deploy/scripts/deploy.sh $(ENV)

sync-env:
	deploy/scripts/idp-sync-env.sh $(ENV)

open:
	kubectl -n traefik port-forward svc/traefik 8000:8000

logs:
	@echo "http://localhost:9428/select/vmui"
	kubectl -n logging port-forward svc/victoria-logs 9428:9428

idp:
	@echo "ZITADEL console: http://$(IDP_HOST):8000/ui/console"
	@echo "login admin@zitadel.localhost, password: kubectl -n shubcord-$(ENV) get secret zitadel -o jsonpath='{.data.admin-password}' | base64 -d"
	kubectl -n traefik port-forward svc/traefik 8000:8000

down:
	@echo "stopping minikube cluster, data and image cache are kept"
	minikube stop

destroy:
	@echo "deleting minikube cluster with all secrets and data"
	minikube delete
