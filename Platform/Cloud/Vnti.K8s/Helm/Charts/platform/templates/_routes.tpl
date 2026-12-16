{{/* Published services: service key, k8s name, host key. Integration hosts carry federation and machine traffic. */}}
{{- define "vnti.routes" -}}
{{- $root := . -}}
{{- $all := list
  (dict "key" "homeApiMain" "name" "home-api-main" "host" "homeApi")
  (dict "key" "homeApiIntegration" "name" "home-api-integration" "host" "homeIntegration")
  (dict "key" "nodeApiMain" "name" "node-api-main" "host" "nodeApi")
  (dict "key" "nodeApiIntegration" "name" "node-api-integration" "host" "nodeIntegration")
  (dict "key" "webTraveller" "name" "web-traveller" "host" "webTraveller")
  (dict "key" "webGovernment" "name" "web-government" "host" "webGovernment")
  (dict "key" "admin" "name" "admin" "host" "admin") -}}
{{- $out := list -}}
{{- range $all -}}
{{- if (index $root.Values.services .key).enabled -}}
{{- $out = append $out (merge (dict "fqdn" (include "vnti.host" (dict "root" $root "key" .host))) .) -}}
{{- end -}}
{{- end -}}
{{- if $root.Values.simulation.deploy -}}
{{- $out = append $out (dict "key" "simulation" "name" "simulation" "host" "simulation" "fqdn" (include "vnti.host" (dict "root" $root "key" "simulation"))) -}}
{{- end -}}
{{- toJson $out -}}
{{- end -}}
