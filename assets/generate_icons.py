"""
ScreenshotDrag Icon Generator
SVG 파일들을 PNG와 ICO로 변환합니다.

필요한 패키지:
  pip install cairosvg pillow

사용법:
  python assets/generate_icons.py
"""

import os
from pathlib import Path

try:
    import cairosvg
    from PIL import Image
    import io
except ImportError as e:
    print("❌ 필요한 패키지가 설치되지 않았습니다.")
    print("다음 명령어를 실행하세요:")
    print("  pip install cairosvg pillow")
    exit(1)

# 현재 스크립트 위치
SCRIPT_DIR = Path(__file__).parent
PROJECT_ROOT = SCRIPT_DIR.parent

def svg_to_png(svg_path, png_path, size):
    """SVG를 PNG로 변환"""
    print(f"  Converting {svg_path.name} → {png_path.name} ({size}x{size})")
    cairosvg.svg2png(
        url=str(svg_path),
        write_to=str(png_path),
        output_width=size,
        output_height=size
    )

def create_ico(png_paths, ico_path):
    """여러 PNG 파일을 하나의 ICO 파일로 결합"""
    print(f"\n  Creating {ico_path.name} from {len(png_paths)} PNG files...")
    
    images = []
    for png_path in png_paths:
        if png_path.exists():
            img = Image.open(png_path)
            images.append(img)
    
    if images:
        # 가장 큰 이미지를 기준으로 ICO 파일 생성
        images[0].save(
            ico_path,
            format='ICO',
            sizes=[(img.width, img.height) for img in images]
        )
        print(f"  ✅ {ico_path.name} created successfully!")
    else:
        print(f"  ❌ No PNG files found to create ICO")

def main():
    print("🎨 ScreenshotDrag Icon Generator\n")
    print("=" * 50)
    
    # 1. SVG → PNG 변환
    print("\n📁 Step 1: Converting SVG to PNG...")
    
    sizes = [16, 32, 48, 256]
    png_files = []
    
    for size in sizes:
        svg_path = SCRIPT_DIR / f"icon-{size}.svg"
        png_path = SCRIPT_DIR / f"icon-{size}.png"
        
        if svg_path.exists():
            svg_to_png(svg_path, png_path, size)
            png_files.append(png_path)
        else:
            print(f"  ⚠️ {svg_path.name} not found, skipping...")
    
    # 2. PNG → ICO 결합
    print("\n🔧 Step 2: Creating ICO file...")
    ico_path = PROJECT_ROOT / "app.ico"
    create_ico(png_files, ico_path)
    
    # 3. 웹용 파비콘 생성
    print("\n🌐 Step 3: Creating web favicons...")
    
    # favicon-16x16.png
    if (SCRIPT_DIR / "icon-16.svg").exists():
        svg_to_png(
            SCRIPT_DIR / "icon-16.svg",
            SCRIPT_DIR / "favicon-16x16.png",
            16
        )
    
    # favicon-32x32.png
    if (SCRIPT_DIR / "icon-32.svg").exists():
        svg_to_png(
            SCRIPT_DIR / "icon-32.svg",
            SCRIPT_DIR / "favicon-32x32.png",
            32
        )
    
    # apple-touch-icon.png (180x180)
    if (SCRIPT_DIR / "icon-256.svg").exists():
        svg_to_png(
            SCRIPT_DIR / "icon-256.svg",
            SCRIPT_DIR / "apple-touch-icon.png",
            180
        )
    
    print("\n" + "=" * 50)
    print("✅ 모든 아이콘이 성공적으로 생성되었습니다!")
    print("\n생성된 파일:")
    print(f"  - {ico_path.relative_to(PROJECT_ROOT)}")
    print(f"  - assets/icon-16.png")
    print(f"  - assets/icon-32.png")
    print(f"  - assets/icon-48.png")
    print(f"  - assets/icon-256.png")
    print(f"  - assets/favicon-16x16.png")
    print(f"  - assets/favicon-32x32.png")
    print(f"  - assets/apple-touch-icon.png")

if __name__ == "__main__":
    main()

