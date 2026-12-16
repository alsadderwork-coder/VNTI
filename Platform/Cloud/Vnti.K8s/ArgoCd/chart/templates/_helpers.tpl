{{/* Environment suffix: explicit .suffix wins; otherwise .env without the "k8s-" prefix. */}}
{{- define "vnti.suffix" -}}
{{- if .suffix -}}{{ .suffix }}{{- else -}}{{ .env | trimPrefix "k8s-" }}{{- end -}}
{{- end -}}

{{/*
Labels on every Argo CD object: product, site, environment, component (platform | infra | project | root), so the
UI's label filter and `argocd app list -l` can pick out one country or one environment. Takes a dict: site, env, component.
*/}}
{{- define "vnti.labels" -}}
vnti.dev/product: vnti
vnti.dev/site: {{ .site }}
{{- if .env }}
vnti.dev/environment: {{ .env }}
{{- end }}
vnti.dev/component: {{ .component }}
{{- end -}}

{{/* The site: required lower-case alpha-2 country code. */}}
{{- define "vnti.site" -}}
{{- $s := required "site is not set: every registration names its country site, e.g. jm" .Values.site -}}
{{- if not (regexMatch "^[a-z]{2}$" $s) -}}
{{- fail (printf "site %q must be a lower-case alpha-2 country code, e.g. jm" $s) -}}
{{- end -}}
{{- $s -}}
{{- end -}}

{{/* Namespace of one environment of the site. Args: site, env dict. */}}
{{- define "vnti.namespace" -}}
vnti-{{ .site }}-{{ include "vnti.suffix" .env }}
{{- end -}}
