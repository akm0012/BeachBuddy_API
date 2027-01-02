const assert = require('node:assert/strict');
const test = require('node:test');
const vm = require('node:vm');
const collection = require('../postman/BeachBuddy.Local.postman_collection.json');

test('fresh Postman sign-ins stay distinct across folders and immediate reruns', () => {
    let sequence = 0;
    const seen = new Set();

    function run(folder, seconds) {
        // Each runner starts without saved changes from previous runs.
        const values = new Map();
        const pm = {
            collectionVariables: { set: (k, v) => values.set(k, v), unset: k => values.delete(k) },
            variables: {
                get: key => key === 'bbLocalMember' ? '1' : values.get(key),
                replaceIn: template => {
                    assert.equal(template, '{{$guid}}');
                    return '00000000-0000-4000-8000-' + String(++sequence).padStart(12, '0');
                }
            }
        };
        for (const item of folder.item.filter(i => i.name.includes('· Sign in on '))) {
            const script = item.event.find(e => e.listen === 'prerequest').script.exec.join('\n');
            vm.runInNewContext(script, { pm, Date: { now: () => seconds * 1000 } });
            const header = item.request.header.find(h => h.key === 'Authorization').value;
            const key = header.match(/^Bearer local-\{\{(\w+Login)\}\}$/)[1];
            const login = values.get(key);
            assert.ok(login && !seen.has(login), folder.name + ' / ' + item.name);
            seen.add(login);
        }
    }

    // The old offsets picked the same second for these folders (T - 25 and T + 30 - 55).
    const start = 1_750_000_000;
    const folder = name => collection.item.find(f => f.name === name);
    run(folder('Members'), start);
    run(folder('Shared tablet'), start + 30);
    run(folder('Authentication'), start + 30);
    assert.equal(seen.size, 6);
    for (const f of collection.item) {
        run(f, start + 30);
        run(f, start + 30);
    }
    assert.equal(seen.size, 6 + 2 * 17);
});
