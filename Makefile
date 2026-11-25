ENV ?= stage
COMPOSE = docker compose --env-file deploy/.env
IDP_HOST = $(if $(filter stage,$(ENV)),auth.stage.shubcord.localhost,auth.shubcord.localhost)
LOCAL_IMAGE_TAG ?= latest
LOCAL_APP_IMAGE ?= shubcord-app:$(LOCAL_IMAGE_TAG)
LOCAL_WORKER_IMAGE ?= shubcord-worker:$(LOCAL_IMAGE_TAG)
LOCAL_REALTIME_IMAGE ?= shubcord-realtime:$(LOCAL_IMAGE_TAG)
LOCAL_WEB_IMAGE ?= shubcord-web:$(LOCAL_IMAGE_TAG)
LOCAL_URL = http://stage.shubcord.localhost:8000

include deploy/scripts/windows-bash.sh

.PHONY: up cluster deploy open logs grafana traces traces-check metrics idp down destroy sync-env compose compose-up compose-down compose-logs docker-build local local-images local-deploy open-bg check-docker

# Docker Compose (single command local cluster)
compose: compose-up

compose-up:
	$(COMPOSE) up --build -d --wait

compose-down:
	$(COMPOSE) down

compose-logs:
	$(COMPOSE) logs -f

docker-build:
	docker build -t ghcr.io/barmingeorge/shubcord-app:latest -f backend/shubcord/app/Dockerfile backend/shubcord
	docker build -t ghcr.io/barmingeorge/shubcord-worker:latest -f backend/shubcord/worker/Dockerfile backend/shubcord
	docker build -t ghcr.io/barmingeorge/shubcord-realtime:latest -f backend/shubcord/realtime/Dockerfile backend/shubcord
	docker build -t ghcr.io/barmingeorge/shubcord-web:latest -f frontend/shubcord/Dockerfile .

# Minikube cluster
up: cluster deploy

check-docker:
	@docker info >/dev/null 2>&1 || { echo "Docker Desktop is not running" >&2; exit 1; }

cluster: check-docker
	minikube start --cpus=4 --memory=6g --cni=calico
	deploy/scripts/cluster.sh

deploy:
	deploy/scripts/secrets.sh $(ENV)
	deploy/scripts/deploy.sh $(ENV)

# Minikube with locally built app, worker and web images, migrations and port-forward.
local: LOCAL_IMAGE_TAG := $(shell date +%s)
local: check-docker cluster local-images local-deploy open-bg
	@echo "Shubcord: $(LOCAL_URL)"

local-images:
	docker build -t $(LOCAL_APP_IMAGE) -f backend/shubcord/app/Dockerfile backend/shubcord
	docker build -t $(LOCAL_WORKER_IMAGE) -f backend/shubcord/worker/Dockerfile backend/shubcord
	docker build -t $(LOCAL_REALTIME_IMAGE) -f backend/shubcord/realtime/Dockerfile backend/shubcord
	docker build -t $(LOCAL_WEB_IMAGE) -f frontend/shubcord/Dockerfile .
	minikube image load $(LOCAL_APP_IMAGE)
	minikube image load $(LOCAL_WORKER_IMAGE)
	minikube image load $(LOCAL_REALTIME_IMAGE)
	minikube image load $(LOCAL_WEB_IMAGE)

local-deploy:
	LOCAL_APP_IMAGE=$(LOCAL_APP_IMAGE) LOCAL_WORKER_IMAGE=$(LOCAL_WORKER_IMAGE) LOCAL_REALTIME_IMAGE=$(LOCAL_REALTIME_IMAGE) LOCAL_WEB_IMAGE=$(LOCAL_WEB_IMAGE) $(MAKE) deploy
	kubectl -n shubcord-$(ENV) rollout status deployment/realtime --timeout=300s

open-bg:
	@if curl -sf -o /dev/null -H 'Host: stage.shubcord.localhost' $(LOCAL_URL); then \
		echo "port 8000 already forwarding"; \
	else \
		nohup kubectl -n traefik port-forward svc/traefik 8000:8000 >/tmp/shubcord-port-forward.log 2>&1 & \
		echo "port-forward started on 8000"; \
	fi

sync-env:
	deploy/scripts/idp-sync-env.sh $(ENV)

open:
	kubectl -n traefik port-forward svc/traefik 8000:8000

logs:
	@echo "http://localhost:9428/select/vmui"
	kubectl -n logging port-forward svc/victoria-logs 9428:9428

grafana:
	@echo "http://localhost:3000  (admin / kubectl -n monitoring get secret grafana -o jsonpath='{.data.admin-password}' | base64 -d)"
	kubectl -n monitoring port-forward svc/grafana 3000:80

traces:
	@echo "http://localhost:10428/select/vmui  (основной просмотр: make grafana, Explore, источник VictoriaTraces)"
	kubectl -n monitoring port-forward svc/victoria-traces 10428:10428

traces-check:
	deploy/scripts/traces-check.sh $(ENV)

metrics:
	@echo "http://localhost:8428/vmui"
	kubectl -n monitoring port-forward svc/victoria-metrics-victoria-metrics-single-server 8428:8428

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
