ENV ?= stage

.PHONY: up cluster deploy open logs grafana metrics

up: cluster deploy

cluster:
	minikube start --cpus=4 --memory=6g --cni=calico
	deploy/scripts/cluster.sh

deploy:
	deploy/scripts/secrets.sh $(ENV)
	deploy/scripts/deploy.sh $(ENV)

open:
	kubectl -n traefik port-forward svc/traefik 8080:80

logs:
	@echo "http://localhost:9428/select/vmui"
	kubectl -n logging port-forward svc/victoria-logs 9428:9428

grafana:
	@echo "http://localhost:3000  (admin / kubectl -n monitoring get secret grafana -o jsonpath='{.data.admin-password}' | base64 -d)"
	kubectl -n monitoring port-forward svc/grafana 3000:80

metrics:
	@echo "http://localhost:8428/vmui"
	kubectl -n monitoring port-forward svc/victoria-metrics-victoria-metrics-single-server 8428:8428
