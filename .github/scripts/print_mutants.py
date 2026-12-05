"""Trial only: prints every tested mutant with the test classes that killed it (or cover it)."""
import glob, json
path = glob.glob('StrykerOutput/*/reports/mutation-report.json')[0]
r = json.load(open(path))
cls = {t['id']: t['name'].rsplit('.', 1)[0].replace('MarkView.Avalonia.Tests.', '')
       for tf in r['testFiles'].values() for t in tf['tests']}
for f, d in sorted(r['files'].items()):
    rel = f.split('/src/MarkView.Avalonia/', 1)[-1]
    for m in d['mutants']:
        st = m['status']
        if st in ('Ignored', 'CompileError'): continue
        ids = m.get('killedBy') if st == 'Killed' else (m.get('coveredBy') or [])
        names = sorted({cls.get(i, '?') for i in ids or []})
        rep = (m.get('replacement') or '').replace('\n', ' ')[:50]
        print(f"MUT|{st}|{rel}|{m['location']['start']['line']}|{m['mutatorName']}|{rep}|{len(names)}|{','.join(names[:40])}")
