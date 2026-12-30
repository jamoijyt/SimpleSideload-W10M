"""Fills build/testphone with folders and small made-up packages, so the app has something to show on a PC."""
import io, os, shutil, zipfile
from PIL import Image, ImageDraw
root = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'build', 'testphone')
shutil.rmtree(root, ignore_errors=True)
def icon(c, shape):
    im = Image.new('RGBA', (88, 88), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    if shape == 'o': d.ellipse([10, 10, 78, 78], fill=c)
    elif shape == '^': d.polygon([(44, 8), (80, 76), (8, 76)], fill=c)
    else: d.rounded_rectangle([12, 12, 76, 76], 14, fill=c)
    b = io.BytesIO(); im.save(b, 'PNG'); return b.getvalue()
def appx(path, name, identity, version, arch='arm', c='#fff', shape='o', pad=0, least='10.0.10586.0', family='Windows.Universal', framework=False):
    m = f'''<?xml version="1.0" encoding="utf-8"?><Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10" xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10">
<Identity Name="{identity}" Publisher="CN=Test" Version="{version}" ProcessorArchitecture="{arch}"/><Properties><DisplayName>{name}</DisplayName>{"<Framework>true</Framework>" if framework else ""}<Logo>Assets\\Store.png</Logo></Properties>
<Dependencies><TargetDeviceFamily Name="{family}" MinVersion="{least}" MaxVersionTested="10.0.15063.0"/></Dependencies>
<Applications><Application Id="App"><uap:VisualElements Square44x44Logo="Assets\\Small.png"/></Application></Applications></Package>'''
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as z:
        z.writestr('AppxManifest.xml', m); z.writestr('Assets/Small.scale-200.png', icon(c, shape))
        if pad: z.writestr(zipfile.ZipInfo('data.bin'), os.urandom(pad))
def xap(path, name, version, c, shape, pad):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as z:
        z.writestr('WMAppManifest.xml', f'<?xml version="1.0"?><Deployment xmlns="http://schemas.microsoft.com/windowsphone/2012/deployment"><App xmlns="" ProductID="{{11111111-2222-3333-4444-555555555555}}" Title="{name}" Version="{version}" Publisher="Test"><IconPath IsRelative="true" IsResource="false">Assets\\ApplicationIcon.png</IconPath></App></Deployment>')
        z.writestr('Assets/ApplicationIcon.png', icon(c, shape)); z.writestr(zipfile.ZipInfo('data.bin'), os.urandom(pad))
D = root + '/phone/Downloads'
for f in ('Documents', 'Music', 'Pictures', 'Videos'): os.makedirs(f'{root}/phone/{f}')
appx(D + '/Lantern_2.4.1.0_ARM.appx', 'Lantern', 'Test.Lantern', '2.4.1.0', c='#ffd75e', pad=8_400_000)
xap(D + '/PixelRunner.xap', 'Pixel Runner', '1.3.0.0', '#ffffff', '^', 3_100_000)
xap(D + '/OldNotes_wp8.xap', 'Old Notes', '2.0.0.0', '#c8e6ff', '#', 900_000)
appx(D + '/untrusted-Radio.appx', 'Pocket Radio', 'Test.Radio', '1.0.9.0', c='#ff8a80', shape='#', pad=1_800_000)
appx(D + '/DeskOnly_x64.appx', 'Desk Only', 'Test.Desk', '5.0.0.0', arch='x86', family='Windows.Desktop', c='#ddd')
appx(D + '/Microsoft.VCLibs.ARM.14.00.appx', 'VCLibs', 'Microsoft.VCLibs.140.00', '14.0.30704.0', framework=True, c='#ddd', shape='#', pad=600_000)
appx(D + '/Tools/Hex #1 100%.appx', 'Hex Tool', 'Test.Hex', '0.9.0.0', c='#b9f6ca')
# test/PretendInstaller.cs gets stuck in a different way for each of these
for i, n in enumerate(('Slow', 'Frozen', 'Stubborn', 'Busy', 'Unsaid', 'Normal')): appx(f'{D}/Stuck/{i}-{n.lower()}.appx', f'{n} app', f'Test.{n}', '1.0.0.0', c='#fff', shape='o^#'[i % 3], pad=1_000_000)
open(D + '/half-downloaded.appxbundle', 'wb').write(os.urandom(500_000))
open(D + '/readme.txt', 'w').write('not shown')
shutil.copy(os.environ['TESTCERT'], D + '/Lantern.cer') if os.environ.get('TESTCERT') else open(D + '/Lantern.cer', 'wb').write(os.urandom(800))
for i in range(300): appx(f'{root}/card/Games/Game {i:03}.appx', f'Game number {i}', f'Test.G{i}', '1.0.0.0', c=['#fff', '#ffd75e', '#b9f6ca', '#c8e6ff'][i % 4], shape='o^#'[i % 3])
xap(root + '/card/CardGame.xap', 'Card Game', '4.1.0.0', '#fff', 'o', 2_000_000)
