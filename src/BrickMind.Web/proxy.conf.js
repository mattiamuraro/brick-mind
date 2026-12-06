// Proxy del dev server Angular verso l'API.
// Aspire inietta l'URL dell'apiservice tramite WithReference(api).
const target =
  process.env.APISERVICE_HTTPS ||
  process.env.APISERVICE_HTTP ||
  process.env['services__apiservice__https__0'] ||
  process.env['services__apiservice__http__0'] ||
  'https://localhost:7343';

module.exports = {
  '/api': {
    target,
    secure: false,
    changeOrigin: true,
  },
};
