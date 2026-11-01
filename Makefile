ENV ?= stage

.PHONY: up cluster deploy open logs

up: cluster deploy

cluster:
	minikube start --cpus=4 --memory=6g --cni=calico
	deploy/scripts/cluster.sh

deploy:
	deploy/scripts/secrets.sh $(ENV)
	deploy/scripts/deploy.sh $(ENV)

open:
	kubectl -n traefik port-forward svc/traefik 8000:80

logs:
	@echo "http://localhost:9428/select/vmui"
	kubectl -n logging port-forward svc/victoria-logs 9428:9428
