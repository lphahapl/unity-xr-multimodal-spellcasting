"""Read-only quality check of original Unity SealFrame JSONL data, one row per file."""
import argparse
import hashlib
import json
from collections import Counter
from pathlib import Path
from statistics import median


def inspect(path):
    labels, sources = Counter(), Counter()
    hands = {side: {'validWristSamples': 0, 'freshVersions': set(), 'jointCounts': []}
             for side in ('left', 'right')}
    times = []
    malformed = 0
    raw = path.read_bytes()
    for line in raw.decode('utf-8-sig').splitlines():
        try:
            frame = json.loads(line)
        except ValueError:
            malformed += 1
            continue
        if not all(isinstance(frame.get(side), dict) for side in hands):
            continue
        times.append(frame['time'])
        labels[frame.get('label', '')] += 1
        sources[frame.get('source', '')] += 1
        for side, quality in hands.items():
            hand = frame[side]
            mask = hand.get('jointValid', [])
            valid = hand.get('fresh') and hand.get('tracked') and len(mask) > 1 and mask[1]
            if valid:
                quality['validWristSamples'] += 1
                quality['freshVersions'].add((hand.get('observedAt'), hand.get('version')))
                quality['jointCounts'].append(sum(mask))
    if not times:
        return None
    for quality in hands.values():
        quality['freshVersions'] = len(quality['freshVersions'])
        values = quality.pop('jointCounts')
        quality['medianValidJointsWithWrist'] = median(values) if values else None
    return {'file': path.name, 'sha256': hashlib.sha256(raw).hexdigest(), 'samples': len(times),
            'malformedLines': malformed, 'duration': round(times[-1] - times[0], 3),
            'labels': dict(labels), 'sources': dict(sources), 'hands': hands}


if __name__ == '__main__':
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('folder', type=Path)
    cli.add_argument('--out', type=Path, required=True)
    opts = cli.parse_args()
    result = [row for path in sorted(opts.folder.rglob('*.jsonl')) if (row := inspect(path))]
    opts.out.write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n', encoding='utf8')
    print(f'{len(result)} raw recordings in {opts.folder}')
