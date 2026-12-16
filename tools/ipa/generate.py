"""Build QingYi's English pronunciation dictionaries from pinned Misaki Git blobs."""
from pathlib import Path
from hashlib import sha1
from concurrent.futures import ThreadPoolExecutor
import subprocess, json, base64, sys, re

RAW=Path(__file__).resolve().parents[2]/'.cache'/'misaki'
COMMIT='fba1236595f2d2bf21d414ba6e57d25256afada3'
FILES={
    'misaki/data/gb_gold.json':'8c7de92c8bf311dcd145fdde163a9d43ffa7d08a',
    'misaki/data/gb_silver.json':'9c9d24390be5cda8a6c102d845ab012fe3d2ae4b',
    'misaki/data/us_gold.json':'8ef4bdc43cf8e29a8d259e674f3c3d60e1b0376b',
    'misaki/data/us_silver.json':'121ba0c4a4ed40d284a58f9fd1fcaa2003613df0',
}

def gitsha(data):
    return sha1(f'blob {len(data)}\0'.encode()+data).hexdigest()

def read(path):
    body=(RAW/Path(path).name).read_bytes()
    if gitsha(body)!=FILES[path]:
        raise ValueError('Unexpected Git blob '+path)
    return body

def fetch(path):
    dest=RAW/Path(path).name
    if dest.is_file() and gitsha(dest.read_bytes())==FILES[path]:
        return
    for url in (
        f'https://raw.githubusercontent.com/hexgrad/misaki/{COMMIT}/{path}',
        f'https://cdn.jsdelivr.net/gh/hexgrad/misaki@{COMMIT}/{path}',
        'https://api.github.com/repos/hexgrad/misaki/git/blobs/'+FILES[path],
    ):
        p=subprocess.run(['curl','--disable','--proto','=https','--compressed','-fsSL','--retry','2','--connect-timeout','12','--max-time','70',url],capture_output=True)
        if p.returncode:
            print(path,p.stderr.decode(errors='replace'),flush=True)
            continue
        data=p.stdout
        if 'api.github.com' in url:
            data=base64.b64decode(json.loads(data)['content'])
        if gitsha(data)!=FILES[path]:continue
        dest.write_bytes(data)
        print(path,len(data),flush=True)
        return
    raise RuntimeError('Failed to fetch '+path)


VOWELS='AIQOWYaiuæɑɒɔəɛɜɪʊʌᵊᵻ'
CONSONANTS='bdfhjklmnpstvwzðŋɡɹɾʃʒʤʧθʔ'
ACCENTS='ˈˌ'
ONSETS=set('''bl bɹ bj pl pɹ pj tɹ tw tj dɹ dw dj kl kɹ kw kj ɡl ɡɹ ɡw ɡj
fl fɹ fj vj θɹ θw ʃɹ ʃw sm sn sl sw sp st sk sj sf ʃj mj nj lj hj
spɹ spl stɹ skɹ skw skj spj stj'''.split())|set(CONSONANTS.replace('ŋ',''))
DISPLAY=str.maketrans({'A':'eɪ','I':'aɪ','Q':'əʊ','O':'oʊ','Y':'ɔɪ','W':'aʊ',
                       'ʤ':'dʒ','ʧ':'tʃ','ᵊ':'ə','ᵻ':'ɪ','ɹ':'r','a':'æ','ɛ':'e'})
C_MARK=re.compile('(['+CONSONANTS+']*)([ˈˌ])')
R_COLOR=re.compile(r'əɹ(?!['+VOWELS+'ˈˌ])')
NEAR=re.compile(r'[ɪʊ]ə')
def reaccent(m):
    cluster,mark=m.groups()
    if not m.start():return mark+cluster
    for i in range(max(len(cluster)-3,0),len(cluster)):
        if cluster[i:] in ONSETS:return cluster[:i]+mark+cluster[i:]
    return cluster+mark

def transcribe(phones,gb):
    if not phones:return ''
    # A monosyllable does not need a lexical stress mark. For longer words
    # relocate the mark to the start of the syllable's consonant onset.
    ps=re.sub(r'([ʃʒkɡθfpb])l(t?s?|d)$',r'\1ᵊl\2',phones)
    ps=re.sub(r'([ʔθ])n(s?)$',r'\1ᵊn\2',ps)
    if not gb:
        if sum(x in VOWELS for x in ps)==1:
            ps=re.sub('[iuɑɔ]',r'\g<0>ː',ps)
        else:
            ps=re.sub('[ˈˌ][iuɑɔ]',r'\g<0>ː',ps)
    scan=NEAR.sub('i',ps) if gb else ps
    if sum(x in VOWELS for x in scan)<2:
        ps=ps.replace('ˈ','').replace('ˌ','')
    else:
        ps=C_MARK.sub(reaccent,ps)
    if gb:
        ps=ps.replace('ɛː','eə').replace('əː','ɜː')
    else:
        ps=R_COLOR.sub('ɚ',ps).replace('ɜɹ','ɝː')
    return ps.translate(DISPLAY)

def collect(accent):
    out={}
    for rank in ('silver','gold'):
        src=json.loads(read(f'misaki/data/{accent}_{rank}.json'))
        for key,entry in sorted(src.items(), key=lambda row:row[0].islower()):
            k=key.lower().replace('’',"'")
            if not re.fullmatch(r"[a-z]+(?:[-'][a-z]+)*",k):continue
            phone=entry if isinstance(entry,str) else entry.get('DEFAULT')
            if not phone or not set(phone).intersection(VOWELS):continue
            if set(phone)-set(VOWELS+CONSONANTS+ACCENTS+'ː'):
                raise ValueError((key, phone))
            out[k]=phone
    for word in ('plugin','plugins','email','ebook','online','website'):
        if word not in out:
            hyphenated={'plugin':'plug-in','plugins':'plug-ins','email':'e-mail',
                        'ebook':'e-book','online':'on-line','website':'web-site'}[word]
            if hyphenated in out:out[word]=out[hyphenated]
    return out

EXTRA = {
  'headphone':['ˈhedfəʊn','ˈhedfoʊn','hˈɛdfQn','hˈɛdfOn'],
  'headphones':['ˈhedfəʊnz','ˈhedfoʊnz','hˈɛdfQnz','hˈɛdfOnz'],
  'microsoft':['ˈmaɪkrəʊsɒft','ˈmaɪkroʊsɔːft','mˈIkɹQsɒft','mˈIkɹOsɔft'],
  'openai':['ˌəʊpən eɪ ˈaɪ','ˌoʊpən eɪ ˈaɪ','ˌQpᵊn A ˈI','ˌOpən A ˈI'],
  'chatgpt':['ˌtʃæt dʒiː piː ˈtiː','ˌtʃæt dʒiː piː ˈtiː','ʧˌat ʤiː piː tˈiː','ʧˌæt ʤi pi tˈi'],
  'iphone':['ˈaɪfəʊn','ˈaɪfoʊn','ˈIfQn','ˈIfOn'],
  'github':['ˈɡɪthʌb','ˈɡɪthʌb','ɡˈɪthʌb','ɡˈɪthʌb'],
  'wifi':['ˈwaɪfaɪ','ˈwaɪfaɪ','wˈIfI','wˈIfI'],
  'youtube':['ˈjuːtjuːb','ˈjuːtuːb','jˈuːtjuːb','jˈutub']
}

def generate(dest):
    RAW.mkdir(exist_ok=True,parents=True)
    with ThreadPoolExecutor(max_workers=4) as pool:
        list(pool.map(fetch,FILES))
    gb,us=collect('gb'),collect('us')
    notice=('Modified for QingYi from hexgrad/misaki '+COMMIT+
            ' (Apache-2.0). Single-word entries merged and normalized. See MISAKI-NOTICE.txt.'
            ' Transcribed to IPA. Paired with source phones and partitioned by first letter.')
    groups={}
    for word in sorted(gb.keys() | us.keys()):
        g,u=gb.get(word,''),us.get(word,'')
        table=groups.setdefault(word[0],{'_notice':notice})
        table[word]=[transcribe(g,True),transcribe(u,False),g,u]
    for word,entry in EXTRA.items():
        groups[word[0]][word]=entry
    dest.mkdir(exist_ok=True,parents=True)
    for letter,table in groups.items():
        (dest/(letter+'.json')).write_bytes(json.dumps(table,ensure_ascii=False,separators=(',',':')).encode())
    print('Words:',sum(len(t)-1 for t in groups.values()))


if __name__=='__main__':
    generate(Path(sys.argv[1]))
