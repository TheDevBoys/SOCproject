// Zet de alerts uit ocsf-alerts.json in je lokale database, via de import van de API.
//
//   node backend/testdata/import-ocsf-alerts.mjs
//
// De backend moet draaien (npm run dev). Het script logt in als de mock-Superuser met
// DevSeed:Password uit je user-secrets. Nog een keer draaien geeft geen dubbele alerts.
// Werkt bewust alleen met localhost, zodat de mockdata niet op staging of productie terechtkomt.
import { execFileSync } from 'node:child_process'
import { readFileSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

const api = 'http://localhost:3001/api'
const project = fileURLToPath(new URL('../SocManagement.Api', import.meta.url))

function stop(message) {
  console.error(message)
  process.exit(1)
}

async function request(path, options = {}) {
  const response = await fetch(api + path, options)
    .catch(() => stop('De backend is niet bereikbaar. Start hem eerst met: npm run dev'))
  if (!response.ok) stop(`${path} gaf ${response.status}: ${await response.text()}`)
  return response
}

const postJson = (body, cookie = '') => ({
  method: 'POST',
  headers: { 'Content-Type': 'application/json', Cookie: cookie },
  body: JSON.stringify(body),
})

const secrets = execFileSync('dotnet', ['user-secrets', 'list', '--project', project], { encoding: 'utf8' })
const password = secrets.match(/^DevSeed:Password = (.*?)\r?$/m)?.[1]
if (!password) stop('DevSeed:Password ontbreekt in je user-secrets.')

const login = await request('/auth/login', postJson({ email: 'k.hendriks@soc.example', password }))
const cookie = login.headers.getSetCookie().map(value => value.split(';')[0]).join('; ')

const alerts = JSON.parse(readFileSync(new URL('ocsf-alerts.json', import.meta.url), 'utf8'))
const customers = await (await request('/tickets/customers', { headers: { Cookie: cookie } })).json()

// De import werkt per klant; de klantnaam staat in metadata.tenant_uid.
for (const [name, items] of Map.groupBy(alerts, alert => alert.metadata.tenant_uid)) {
  const customer = customers.find(item => item.name === name)
  if (!customer) {
    console.warn(`${name ?? 'Zonder klant'}: ${items.length} overgeslagen, deze klant staat niet in de database`)
    continue
  }

  const response = await request(`/alerts/ingest/ocsf?customerId=${customer.id}`, postJson(items, cookie))
  const { accepted, duplicates, rejected } = await response.json()
  console.log(`${name}: ${accepted} toegevoegd, ${duplicates} stonden er al, ${rejected.length} geweigerd`)
  if (rejected.length > 0) console.log(`  Eerste reden: ${rejected[0].error}`)
}
