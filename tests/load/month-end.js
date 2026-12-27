// Spec 0017: the month end. 50 users open the scorecard, the quote list and the collections, and
// record collections, while one address floods the public quote page.
//
// This script only asks and counts. The verdict is LoadReport's (tests/Scorecard.Api.IntegrationTests/Load),
// which also starts it: every __ENV value below comes from LoadStack.
import http from 'k6/http';
import exec from 'k6/execution';
import { fail, sleep } from 'k6';
import { Counter, Trend } from 'k6/metrics';

const BASE = __ENV.LOAD_BASE_URL;
const USERS = JSON.parse(__ENV.LOAD_USERS);
const PUBLIC_QUOTES = JSON.parse(__ENV.LOAD_PUBLIC_QUOTES);
const COLLECTORS = Number(__ENV.LOAD_COLLECTORS);
const QUOTES = Number(__ENV.LOAD_QUOTES);
const OPEN_QUOTES = Number(__ENV.LOAD_OPEN_QUOTES);

const BURST_START_SECONDS = 20;
const BURST_REQUESTS = 60;

// Documentation addresses (RFC 5737), like the users' own.
const BURST_ADDRESS = '203.0.113.10';
const NEIGHBOUR_ADDRESS = '203.0.113.20';

// Shorter than gracefulStop, so a request that hangs ends as an unexpected answer. k6 counts nothing
// of an iteration it has to cut.
const TIMEOUT = '20s';

const scorecardMs = new Trend('scorecard_ms');
const quotesMs = new Trend('quotes_ms');
const loadMs = new Trend('load_ms');
const unexpected = new Counter('unexpected');
const publicServed = new Counter('public_served');
const publicRefused = new Counter('public_refused');
const publicRefusedWithoutWait = new Counter('public_refused_without_wait');
const publicOther = new Counter('public_other');
const neighbourServedMeanwhile = new Counter('neighbour_served_meanwhile');
const neighbourOther = new Counter('neighbour_other');
const rounds = USERS.map((_, i) => new Counter(`rounds_${i}`));

export const options = {
  setupTimeout: '60s',
  summaryTrendStats: ['count', 'max', 'p(95)'],
  scenarios: {
    // One scenario per user: VU numbers come from a pool that all scenarios share, so __VU does not
    // say which user a VU is. The scenario's own env does.
    ...Object.fromEntries(
      USERS.map((_, i) => [
        `user_${i}`,
        { executor: 'constant-vus', vus: 1, duration: '60s', gracefulStop: '30s', exec: 'monthEnd', env: { USER: String(i) } },
      ]),
    ),
    burst: {
      executor: 'shared-iterations',
      vus: 10,
      iterations: BURST_REQUESTS,
      startTime: `${BURST_START_SECONDS}s`,
      maxDuration: '40s',
      gracefulStop: '30s',
      exec: 'burst',
    },
    neighbour: { executor: 'constant-vus', vus: 1, duration: '60s', gracefulStop: '30s', exec: 'neighbour' },
  },
};

export function setup() {
  const answers = http.batch(
    USERS.map((user) => ({
      method: 'POST',
      url: `${BASE}/api/auth/login`,
      body: JSON.stringify({ email: user.email, password: __ENV.LOAD_PASSWORD }),
      params: { headers: { 'Content-Type': 'application/json', 'X-Forwarded-For': user.address }, timeout: TIMEOUT },
    })),
  );
  const tokens = answers.map((answer, i) =>
    answer.status === 200 ? answer.json('accessToken') : fail(`user ${i} could not sign in: ${answer.status}`),
  );
  const keys = PUBLIC_QUOTES.map((quote) => {
    const owner = USERS.findIndex((user) => user.email === quote.ownerEmail);
    const link = http.post(`${BASE}/api/quotes/${quote.id}/approval-link`, null, as(owner, tokens[owner], 'link'));
    return link.status === 201 ? link.json('key') : fail(`no customer link: ${link.status}`);
  });
  return { tokens, keys };
}

/** What one user's screens ask for, then the time to look at them. */
export function monthEnd(data) {
  const i = Number(__ENV.USER);
  try {
    round(USERS[i], (name) => as(i, data.tokens[i], name));
  } catch (error) {
    unexpectedAnswer('round', error.name);
  }
  rounds[i].add(1);
  sleep(2 + Math.random() * 2);
  loadMs.add(Date.now() - exec.scenario.startTime);
}

/** One address asks for a customer's quote far more often than a customer would. */
export function burst(data) {
  const answer = openPublicQuote(data.keys[0], BURST_ADDRESS);
  if (showsQuote(answer, PUBLIC_QUOTES[0])) {
    publicServed.add(1);
  } else if (answer.status !== 429) {
    publicOther.add(1);
    console.error(`public page, burst: ${answer.status}`);
  } else if (Number(answer.headers['Retry-After']) > 0) {
    publicRefused.add(1);
  } else {
    publicRefusedWithoutWait.add(1);
  }
}

/** Another customer, at another address, now and then. */
export function neighbour(data) {
  const meanwhile = Date.now() - exec.scenario.startTime > BURST_START_SECONDS * 1000;
  const answer = openPublicQuote(data.keys[1], NEIGHBOUR_ADDRESS);
  if (!showsQuote(answer, PUBLIC_QUOTES[1])) {
    neighbourOther.add(1);
    console.error(`public page, neighbour: ${answer.status}`);
  } else if (meanwhile) {
    neighbourServedMeanwhile.add(1);
  }
  sleep(5);
}

/** Only the numbers: the raw summary also holds setup()'s result, that is the tokens and the keys. */
export function handleSummary({ metrics }) {
  const values = (name) => (metrics[name] ? metrics[name].values : {});
  const count = (name) => values(name).count || 0;
  const timing = (name) => ({ p95: values(name)['p(95)'], count: count(name) });
  return {
    stdout: JSON.stringify({
      scorecard: timing('scorecard_ms'),
      quotes: timing('quotes_ms'),
      unexpected: count('unexpected'),
      loadMs: values('load_ms').max,
      rounds: USERS.map((_, i) => count(`rounds_${i}`)),
      public: {
        served: count('public_served'),
        refused: count('public_refused'),
        refusedWithoutWait: count('public_refused_without_wait'),
        other: count('public_other'),
      },
      neighbour: { servedMeanwhile: count('neighbour_served_meanwhile'), other: count('neighbour_other') },
    }),
  };
}

function round(user, params) {
  const scorecard = http.get(`${BASE}/api/scorecard`, params('scorecard'));
  scorecardMs.add(scorecard.timings.duration);
  expect(scorecard, 'scorecard', isFilledScorecard);
  if (user.role === 'Viewer') {
    return;
  }

  // Only the Owner and Finance read the whole organization's quotes; Sales' shorter list is not measured,
  // it would hide a slow one.
  const quotes = http.get(`${BASE}/api/quotes`, params('quotes'));
  if (user.role === 'Sales') {
    expect(quotes, 'quotes', (list) => list.items.length > 0 && list.items.length < QUOTES);
  } else {
    quotesMs.add(quotes.timings.duration);
    expect(quotes, 'quotes', (list) => list.items.length === QUOTES && list.summary.openCount === OPEN_QUOTES);
  }

  const collections = http.get(`${BASE}/api/collections?view=thisMonth`, params('collections'));
  const due = expect(collections, 'collections', (list) => list.items.length > 0);
  if (user.share !== null && due) {
    collect(user, due, params('collect'));
  }
}

/** Finance marks the first line of its own share as collected today. */
function collect(user, due, params) {
  const line = due.items.find((item) => Number(item.jobNumber.split('-')[1]) % COLLECTORS === user.share);
  if (!line) {
    unexpectedAnswer('collect', 'no line left in this share');
    return;
  }
  const body = JSON.stringify({ version: line.jobVersion, collectedOn: due.today, amount: line.amount, note: null });
  const answer = http.post(`${BASE}/api/jobs/${line.jobId}/lines/${line.lineId}/collect`, body, params);
  expect(answer, 'collect', (job) => job.lines.some((l) => l.id === line.lineId && l.status === 'Collected'));
}

/** Every part the seeded data fills. The month's own income may be empty on its first day. */
function isFilledScorecard(card) {
  return (
    card.openQuoteCount === OPEN_QUOTES &&
    Number(card.openPipeline) > 0 &&
    Number(card.quarterTarget) > 0 &&
    Number(card.monthExpense) > 0 &&
    card.overdueCount > 0 &&
    card.overdueItems.length === card.overdueCount &&
    card.lastSixMonths.length === 6 &&
    card.lastSixMonths.some((point) => Number(point.actual) > 0) &&
    card.expenseBreakdown.length > 0
  );
}

/** The answer's body when it is a 200 with the expected content; else null, and it is counted. */
function expect(answer, name, holds) {
  let body = null;
  if (answer.status === 200) {
    try {
      const read = answer.json();
      body = holds(read) ? read : null;
    } catch {
      body = null;
    }
  }
  if (body === null) {
    unexpectedAnswer(name, answer.status === 200 ? '200 without the expected content' : String(answer.status));
  }
  return body;
}

/** Status 0 is a request without an answer: a timeout or a broken connection. */
function unexpectedAnswer(name, what) {
  unexpected.add(1);
  console.error(`unexpected answer: ${name}: ${what}`);
}

function openPublicQuote(key, address) {
  return http.get(`${BASE}/public/quote`, {
    headers: { Authorization: `QuoteKey ${key}`, 'X-Forwarded-For': address },
    timeout: TIMEOUT,
    tags: { name: 'public' },
  });
}

function showsQuote(answer, quote) {
  return answer.status === 200 && answer.json('number') === quote.number;
}

function as(i, token, name) {
  return {
    headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json', 'X-Forwarded-For': USERS[i].address },
    timeout: TIMEOUT,
    tags: { name },
  };
}
