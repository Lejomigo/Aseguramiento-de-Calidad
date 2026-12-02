"""Cliente mínimo de la API REST de Jira Cloud (solo biblioteca estándar).

Lo comparten el agente de casos de prueba (escribe en Jira) y la auditoría (lee de Jira).
Credenciales por variables de entorno, guardadas como secretos en GitHub:
  JIRA_BASE_URL   https://est-team-ic4r5368.atlassian.net (valor por defecto)
  JIRA_EMAIL      correo de la cuenta de Atlassian
  JIRA_API_TOKEN  token creado en https://id.atlassian.com/manage-profile/security/api-tokens
"""
import base64
import json
import os
import urllib.error
import urllib.request

BASE_POR_DEFECTO = "https://est-team-ic4r5368.atlassian.net"


class JiraError(RuntimeError):
    pass


class Jira:
    def __init__(self, base_url, email, token):
        self.base = base_url.rstrip("/")
        credencial = base64.b64encode(f"{email}:{token}".encode()).decode()
        self.headers = {
            "Authorization": f"Basic {credencial}",
            "Accept": "application/json",
            "Content-Type": "application/json",
        }

    @classmethod
    def desde_entorno(cls):
        """Devuelve un cliente, o None si faltan credenciales (modo simulación)."""
        email = os.environ.get("JIRA_EMAIL", "").strip()
        token = os.environ.get("JIRA_API_TOKEN", "").strip()
        if not email or not token:
            return None
        return cls(os.environ.get("JIRA_BASE_URL", BASE_POR_DEFECTO), email, token)

    def _pedir(self, metodo, ruta, cuerpo=None):
        datos = json.dumps(cuerpo).encode("utf-8") if cuerpo is not None else None
        req = urllib.request.Request(self.base + ruta, data=datos, headers=self.headers, method=metodo)
        try:
            with urllib.request.urlopen(req, timeout=30) as resp:
                texto = resp.read().decode("utf-8")
                return json.loads(texto) if texto else {}
        except urllib.error.HTTPError as e:
            detalle = e.read().decode("utf-8", "replace")[:500]
            raise JiraError(f"{metodo} {ruta} -> HTTP {e.code}: {detalle}") from None

    def buscar(self, jql, campos, maximo=1000):
        """Busca incidencias con JQL (endpoint /search/jql, con paginación por token)."""
        resultados, token = [], None
        while len(resultados) < maximo:
            cuerpo = {"jql": jql, "fields": campos, "maxResults": 100}
            if token:
                cuerpo["nextPageToken"] = token
            pagina = self._pedir("POST", "/rest/api/3/search/jql", cuerpo)
            resultados.extend(pagina.get("issues", []))
            token = pagina.get("nextPageToken")
            if not token or pagina.get("isLast", True):
                break
        return resultados

    def existe_etiqueta(self, proyecto, etiqueta):
        jql = f'project = {proyecto} AND labels = "{etiqueta}"'
        return bool(self.buscar(jql, ["summary"], maximo=1))

    def campos(self):
        """Lista de campos del sitio (id y nombre), para encontrar los personalizados por nombre."""
        return self._pedir("GET", "/rest/api/3/field")

    def comentar(self, clave, texto):
        """Agrega un comentario (API v2: admite formato wiki, con tablas ||encabezado||)."""
        return self._pedir("POST", f"/rest/api/2/issue/{clave}/comment", {"body": texto})

    def crear(self, campos):
        """Crea una incidencia (API v2: la descripción admite texto con formato wiki)."""
        return self._pedir("POST", "/rest/api/2/issue", {"fields": campos})["key"]
