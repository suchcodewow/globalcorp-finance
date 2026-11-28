{{- define "finance.name" -}}globalcorp-finance{{- end -}}

{{- define "finance.labels" -}}
app.kubernetes.io/name: {{ include "finance.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
app.kubernetes.io/version: {{ .Values.image.tag | quote }}
app.kubernetes.io/part-of: globalcorp
app.kubernetes.io/managed-by: {{ .Release.Service }}
{{- end -}}

{{- define "finance.selectorLabels" -}}
app.kubernetes.io/name: {{ include "finance.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
{{- end -}}
