# OpenBao v2.7.1 (digest compose.openbao.yaml ile sabitlenmistir).
ui = false
disable_mlock = true
log_level = "warn"
api_addr = "https://openbao:8200"
cluster_addr = "https://openbao:8201"

storage "raft" {
  path = "/openbao/file"
  node_id = "tbp-openbao-local-1"
}

listener "tcp" {
  address = "0.0.0.0:8200"
  cluster_address = "0.0.0.0:8201"
  tls_disable = false
  tls_cert_file = "/openbao/config/tls/server.crt"
  tls_key_file = "/openbao/config/tls/server.key"
  tls_min_version = "tls12"
  tls_max_version = "tls13"
}

audit "file" "tbp-audit" {
  options {
    file_path = "/openbao/logs/audit.log"
    log_raw = "false"
    hmac_accessor = "true"
  }
}
