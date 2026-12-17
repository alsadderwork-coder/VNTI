{{/* The site (country deployment) this release renders. Required, a lower-case alpha-2 code. */}}
{{- define "vnti.site" -}}
{{- $s := required "site is not set: every release names its country site, e.g. jm" .Values.site -}}
{{- if not (regexMatch "^[a-z]{2}$" $s) -}}
{{- fail (printf "site %q must be a lower-case alpha-2 country code, e.g. jm" $s) -}}
{{- end -}}
{{- $s -}}
{{- end -}}

{{/* The country of this site: the catalogue entry for the site, overridden by any field set under country. */}}
{{- define "vnti.country" -}}
{{- $site := include "vnti.site" . -}}
{{- $c := deepCopy (index (.Values.countries | default dict) $site | default dict) -}}
{{- range $k, $v := .Values.country }}{{ if not (kindIs "invalid" $v) }}{{ if or (not (kindIs "string" $v)) $v }}{{ $_ := set $c $k $v }}{{ end }}{{ end }}{{ end -}}
{{- if not $c.code }}{{ $_ := set $c "code" (upper $site) }}{{ end -}}
{{- toJson $c -}}
{{- end -}}

{{- define "vnti.countryCode" -}}
{{- $c := (include "vnti.country" . | fromJson).code -}}
{{- if ne (lower $c) (include "vnti.site" .) -}}
{{- fail (printf "country.code %q does not match site %q" $c .Values.site) -}}
{{- end -}}
{{- $c -}}
{{- end -}}

{{/* Public host of a service: hosts.<key>, else <prefix>-<site>.<domain>. Args: root, key. */}}
{{- define "vnti.host" -}}
{{- $root := .root -}}
{{- $prefixes := dict "homeApi" "home" "homeIntegration" "home-%s-integration" "nodeApi" "node" "nodeIntegration" "node-%s-integration" "webTraveller" "travel" "webGovernment" "gov" "simulation" "sim" -}}
{{- with index $root.Values.hosts .key -}}{{ . }}{{- else -}}
{{- $site := default (include "vnti.site" $root) .site -}}
{{- $domain := default $root.Values.domain .domain -}}
{{- $p := index $prefixes .key -}}
{{- $name := ternary (printf $p $site) (printf "%s-%s" $p $site) (contains "%s" $p) -}}
{{- if eq .key "simulation" }}{{ $name = "sim" }}{{ end -}}
{{- printf "%s.%s" $name (required "domain is not set (or set hosts.<service>)" $domain) -}}
{{- end -}}
{{- end -}}

{{/* Public URL of a service: <publicScheme>://<host>. Args as vnti.host. */}}
{{- define "vnti.url" -}}
{{- printf "%s://%s" .root.Values.publicScheme (include "vnti.host" .) -}}
{{- end -}}

{{- define "vnti.labels" -}}
app.kubernetes.io/part-of: vnti
app.kubernetes.io/instance: {{ .Release.Name }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
vnti.dev/site: {{ include "vnti.site" . }}
helm.sh/chart: {{ printf "%s-%s" .Chart.Name .Chart.Version }}
{{- end -}}

{{/* Image reference. Args: root, image (backplane|traveller-portal|government-portal), tagKey. */}}
{{- define "vnti.image" -}}
{{- $root := .root -}}
{{- $tag := index $root.Values.imageTags .tagKey | default "" -}}
{{- if and $root.Values.requireImageTags (not $tag) -}}
{{- fail (printf "imageTags.%s is not set (requireImageTags is true)" .tagKey) -}}
{{- end -}}
{{- $repo := required "imageRepository is not set" $root.Values.imageRepository -}}
{{- printf "%s/%s:%s" (trimSuffix "/" $repo) .image (default "latest" $tag) -}}
{{- end -}}

{{/* In-cluster URL of a service of this release. */}}
{{- define "vnti.svcUrl" -}}
http://{{ . }}
{{- end -}}

{{/* Members with resolved URLs: list of dicts code, lower, homeIntegrationUrl, nodeIntegrationUrl, nodeApi, webTraveller. */}}
{{- define "vnti.members" -}}
{{- $root := . -}}
{{- $out := list -}}
{{- range $root.Values.members -}}
{{- $lower := lower .code -}}
{{- $domain := default $root.Values.domain .domain -}}
{{- $m := dict "code" .code "lower" $lower -}}
{{- $_ := set $m "homeIntegrationUrl" (default (include "vnti.url" (dict "root" $root "key" "homeIntegration" "site" $lower "domain" $domain)) .homeIntegrationUrl) -}}
{{- $_ := set $m "nodeIntegrationUrl" (default (include "vnti.url" (dict "root" $root "key" "nodeIntegration" "site" $lower "domain" $domain)) .nodeIntegrationUrl) -}}
{{- $_ := set $m "nodeApi" (printf "%s://%s" $root.Values.publicScheme (default (include "vnti.host" (dict "root" $root "key" "nodeApi" "site" $lower "domain" $domain)) .nodeApiHost)) -}}
{{- $_ := set $m "webTraveller" (printf "%s://%s" $root.Values.publicScheme (default (include "vnti.host" (dict "root" $root "key" "webTraveller" "site" $lower "domain" $domain)) .webTravellerHost)) -}}
{{- $out = append $out $m -}}
{{- end -}}
{{- toJson $out -}}
{{- end -}}

{{/*
Environment shared by the home and node hosts (ADR-043, ADR-045, ADR-058): Redis, Kafka, OpenSearch, object storage switches, forwarded
headers, business address. Arg: root.
*/}}
{{- define "vnti.commonEnv" -}}
{{- $root := . -}}
ASPNETCORE_ENVIRONMENT: {{ $root.Values.environment | quote }}
Deployment__CountryCode: {{ include "vnti.countryCode" $root | quote }}
Deployment__Audience: vnti
Business__Address: "http://business"
Redis__IsEnabled: {{ $root.Values.redis.enabled | quote }}
Redis__ConnectionString: {{ $root.Values.redis.connectionString | quote }}
Kafka__Enabled: {{ $root.Values.kafka.enabled | quote }}
Kafka__BootstrapServers: {{ $root.Values.kafka.bootstrapServers | quote }}
Kafka__Partitions: {{ $root.Values.kafka.partitions | quote }}
Kafka__ReplicationFactor: {{ $root.Values.kafka.replicationFactor | quote }}
Kafka__ConcurrencyLimit: {{ $root.Values.kafka.concurrencyLimit | quote }}
OpenSearch__IsEnabled: {{ $root.Values.openSearch.enabled | quote }}
OpenSearch__Url: {{ $root.Values.openSearch.url | quote }}
OpenSearch__IndexPrefix: {{ $root.Values.openSearch.indexPrefix | quote }}
ObjectStorage__Enabled: {{ $root.Values.objectStorage.enabled | quote }}
ObjectStorage__ServiceUrl: {{ $root.Values.objectStorage.serviceUrl | quote }}
ObjectStorage__CreateBucket: {{ $root.Values.objectStorage.createBucket | quote }}
ForwardedHeaders__TrustedNetworks__0: {{ $root.Values.podNetwork | quote }}
Federation__TrustBundlePath: /trust/trust-bundle.json
{{- if $root.Values.secrets.pinnedRoots }}
Federation__PinnedRootsPath: /pinned/pinned-roots.json
{{- end }}
{{- if $root.Values.simulation.enabled }}
Providers__SimulatorBaseUrl: {{ required "simulation.baseUrl is required when simulation.enabled" $root.Values.simulation.baseUrl | quote }}
{{- end }}
{{- end -}}

{{/*
One workload: ConfigMap (settings), Deployment, Service, PodDisruptionBudget, optional HPA and NetworkPolicy.
Args: root, key (services.<key>), name, image, tagKey, project (.NET project for the backplane image, empty for a
portal), port, probe (http|tcp|portal), envSecret, keysSecret, trust (bool), config (map), from (extra NetworkPolicy
peers, list), published (bool: reachable from the ingress controller).
*/}}
{{- define "vnti.workload" -}}
{{- $root := .root -}}
{{- $svc := index $root.Values.services .key -}}
{{- $name := .name -}}
{{- $labels := include "vnti.labels" $root -}}
{{- $config := .config -}}
{{- range $k, $v := ($svc.env | default dict) }}{{ $_ := set $config $k $v }}{{ end -}}
---
apiVersion: v1
kind: ConfigMap
metadata:
  name: {{ $name }}-settings
  labels:
    {{- $labels | nindent 4 }}
    app.kubernetes.io/name: {{ $name }}
data:
  {{- range $k, $v := $config }}
  {{ $k }}: {{ $v | toString | quote }}
  {{- end }}
---
apiVersion: apps/v1
kind: Deployment
metadata:
  name: {{ $name }}
  labels:
    {{- $labels | nindent 4 }}
    app.kubernetes.io/name: {{ $name }}
spec:
  replicas: {{ $svc.replicas | default 1 }}
  revisionHistoryLimit: 5
  selector:
    matchLabels:
      app.kubernetes.io/instance: {{ $root.Release.Name }}
      app.kubernetes.io/name: {{ $name }}
  template:
    metadata:
      labels:
        app.kubernetes.io/instance: {{ $root.Release.Name }}
        app.kubernetes.io/name: {{ $name }}
        app.kubernetes.io/part-of: vnti
      annotations:
        checksum/settings: {{ toJson $config | sha256sum }}
    spec:
      automountServiceAccountToken: false
      {{- with $root.Values.imagePullSecret.name }}
      imagePullSecrets:
        - name: {{ . }}
      {{- end }}
      securityContext:
        {{- toYaml $root.Values.podSecurityContext | nindent 8 }}
      containers:
        - name: {{ $name }}
          image: {{ include "vnti.image" (dict "root" $root "image" .image "tagKey" .tagKey) }}
          imagePullPolicy: {{ $root.Values.imagePullPolicy }}
          {{- if .project }}
          # run.sh "-" skips the env file: settings come from the Secret and ConfigMap below.
          args: ["-", {{ .project | quote }}]
          {{- end }}
          ports:
            - name: http
              containerPort: {{ .port }}
          # Secret first, ConfigMap last: for a key in both, the chart's setting wins (Kubernetes takes the last).
          envFrom:
            {{- if .envSecret }}
            - secretRef:
                name: {{ .envSecret }}
            {{- end }}
            - configMapRef:
                name: {{ $name }}-settings
          {{- $probe := dict "httpGet" (dict "path" "/health" "port" "http") -}}
          {{- if eq .probe "tcp" }}{{ $probe = dict "tcpSocket" (dict "port" "http") }}{{ end -}}
          {{- if eq .probe "portal" }}{{ $probe = dict "httpGet" (dict "path" "/" "port" "http") }}{{ end }}
          startupProbe:
            {{- toYaml $probe | nindent 12 }}
            periodSeconds: 3
            failureThreshold: 60
          readinessProbe:
            {{- toYaml $probe | nindent 12 }}
            periodSeconds: 10
            failureThreshold: 3
          livenessProbe:
            {{- toYaml $probe | nindent 12 }}
            periodSeconds: 15
            failureThreshold: 6
          resources:
            {{- toYaml $svc.resources | nindent 12 }}
          securityContext:
            {{- toYaml $root.Values.securityContext | nindent 12 }}
          volumeMounts:
            - name: tmp
              mountPath: /tmp
            {{- if .keysSecret }}
            - name: keys
              mountPath: /secrets
              readOnly: true
            {{- end }}
            {{- if .trust }}
            - name: trust
              mountPath: /trust
              readOnly: true
            {{- if $root.Values.secrets.pinnedRoots }}
            - name: pinned
              mountPath: /pinned
              readOnly: true
            {{- end }}
            {{- end }}
      volumes:
        - name: tmp
          emptyDir: { sizeLimit: 256Mi }
        {{- if .keysSecret }}
        - name: keys
          secret:
            secretName: {{ .keysSecret }}
            defaultMode: 0440
        {{- end }}
        {{- if .trust }}
        # A ConfigMap volume (not subPath) so a new bundle reaches the pod and the loader reloads it.
        - name: trust
          configMap:
            name: {{ $root.Values.secrets.trustBundle }}
        {{- if $root.Values.secrets.pinnedRoots }}
        - name: pinned
          configMap:
            name: {{ $root.Values.secrets.pinnedRoots }}
        {{- end }}
        {{- end }}
      {{- with $svc.nodeSelector }}
      nodeSelector:
        {{- toYaml . | nindent 8 }}
      {{- end }}
      topologySpreadConstraints:
        - maxSkew: 1
          topologyKey: kubernetes.io/hostname
          whenUnsatisfiable: ScheduleAnyway
          labelSelector:
            matchLabels:
              app.kubernetes.io/instance: {{ $root.Release.Name }}
              app.kubernetes.io/name: {{ $name }}
---
apiVersion: v1
kind: Service
metadata:
  name: {{ $name }}
  labels:
    {{- $labels | nindent 4 }}
    app.kubernetes.io/name: {{ $name }}
spec:
  type: ClusterIP
  selector:
    app.kubernetes.io/instance: {{ $root.Release.Name }}
    app.kubernetes.io/name: {{ $name }}
  ports:
    - name: http
      port: 80
      targetPort: http
      {{- if eq .probe "tcp" }}
      appProtocol: kubernetes.io/h2c
      {{- end }}
{{- if gt (int ($svc.replicas | default 1)) 1 }}
---
apiVersion: policy/v1
kind: PodDisruptionBudget
metadata:
  name: {{ $name }}
  labels:
    {{- $labels | nindent 4 }}
spec:
  minAvailable: 1
  selector:
    matchLabels:
      app.kubernetes.io/instance: {{ $root.Release.Name }}
      app.kubernetes.io/name: {{ $name }}
{{- end }}
{{- $hpa := $svc.hpa | default dict -}}
{{- if or $hpa.enabled (and $root.Values.hpa.enabled (ne (toString $hpa.enabled) "false")) }}
---
apiVersion: autoscaling/v2
kind: HorizontalPodAutoscaler
metadata:
  name: {{ $name }}
  labels:
    {{- $labels | nindent 4 }}
spec:
  scaleTargetRef:
    apiVersion: apps/v1
    kind: Deployment
    name: {{ $name }}
  minReplicas: {{ $hpa.min | default $svc.replicas | default 1 }}
  maxReplicas: {{ $hpa.max | default (mul 3 ($svc.replicas | default 1)) }}
  metrics:
    - type: Resource
      resource:
        name: cpu
        target:
          type: Utilization
          averageUtilization: {{ $hpa.cpu | default $root.Values.hpa.cpuUtilization }}
{{- end }}
{{- if $root.Values.networkPolicy.enabled }}
---
apiVersion: networking.k8s.io/v1
kind: NetworkPolicy
metadata:
  name: {{ $name }}
  labels:
    {{- $labels | nindent 4 }}
spec:
  podSelector:
    matchLabels:
      app.kubernetes.io/instance: {{ $root.Release.Name }}
      app.kubernetes.io/name: {{ $name }}
  policyTypes: [Ingress]
  ingress:
    - from:
        {{- if .from }}
        {{- toYaml .from | nindent 8 }}
        {{- else }}
        - podSelector: {}
        {{- end }}
        {{- if .published }}
        {{- toYaml $root.Values.networkPolicy.ingressFrom | nindent 8 }}
        {{- end }}
      ports:
        - port: {{ .port }}
          protocol: TCP
{{- end }}
{{- end -}}
