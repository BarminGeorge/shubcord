{{- define "app.image" -}}
{{- $root := index . 0 -}}
{{- $name := index . 1 -}}
{{- $svc := index . 2 -}}
{{- if $svc.image -}}
{{ $svc.image }}
{{- else if $root.Values.placeholders -}}
traefik/whoami:v1.12.0
{{- else -}}
{{ $root.Values.image.repository }}-{{ $name }}:{{ required "image.tag is required" $root.Values.image.tag }}
{{- end -}}
{{- end -}}

{{- define "app.env.aspnet" }}
- name: ASPNETCORE_HTTP_PORTS
  value: "80"
{{- end }}

{{- define "app.env.postgres" }}
- name: POSTGRES_PASSWORD
  valueFrom:
    secretKeyRef:
      name: postgres
      key: password
- name: ConnectionStrings__Postgres
  value: Host=postgres;Port=5432;Database=shubcord;Username=shubcord;Password=$(POSTGRES_PASSWORD)
{{- end }}

{{- define "app.env.rabbitmq" }}
- name: RabbitMq__Host
  value: rabbitmq
- name: RabbitMq__Username
  value: shubcord
- name: RabbitMq__Password
  valueFrom:
    secretKeyRef:
      name: rabbitmq
      key: password
{{- end }}

{{- define "app.env.appUrl" }}
- name: InternalApi__AppUrl
  value: http://app
{{- end }}

{{- define "app.env.internalApi" }}
- name: InternalApi__Key
  valueFrom:
    secretKeyRef:
      name: internal-api
      key: password
{{- end }}

{{- define "app.env.tracing" }}
{{- $root := index . 0 }}
{{- $name := index . 1 }}
- name: OTEL_SERVICE_NAME
  value: {{ $name }}
- name: OTEL_RESOURCE_ATTRIBUTES
  value: deployment.environment.name={{ $root.Release.Namespace }}
- name: OTEL_EXPORTER_OTLP_ENDPOINT
  value: {{ $root.Values.tracing.endpoint | quote }}
- name: OTEL_EXPORTER_OTLP_PROTOCOL
  value: http/protobuf
- name: OTEL_TRACES_SAMPLER
  value: parentbased_traceidratio
- name: OTEL_TRACES_SAMPLER_ARG
  value: {{ $root.Values.tracing.sampleRatio | quote }}
{{- end }}

{{- define "app.podSecurity" }}
automountServiceAccountToken: false
imagePullSecrets:
  - name: ghcr
securityContext:
  runAsNonRoot: true
  runAsUser: 10001
  runAsGroup: 10001
  seccompProfile:
    type: RuntimeDefault
  sysctls:
    - name: net.ipv4.ip_unprivileged_port_start
      value: "80"
{{- end }}

{{- define "app.containerSecurity" }}
resources:
  requests:
    cpu: 50m
    memory: 128Mi
    ephemeral-storage: 64Mi
  limits:
    memory: 256Mi
    ephemeral-storage: 256Mi
securityContext:
  allowPrivilegeEscalation: false
  readOnlyRootFilesystem: true
  capabilities:
    drop: ["ALL"]
{{- end }}
