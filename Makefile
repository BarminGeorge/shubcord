ENV ?= stage

.PHONY: up cluster deploy open

up: cluster deploy

cluster:
	minikube start --cpus=4 --memory=6g --cni=calico
	deploy/scripts/cluster.sh

deploy:
	deploy/scripts/secrets.sh $(ENV)
	deploy/scripts/deploy.sh $(ENV)

open:
	kubectl -n traefik port-forward svc/traefik 8080:80
