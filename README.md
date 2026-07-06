# SpriteScrollView

**SpriteRenderer** 기반 가로 스크롤 뷰 — Canvas 없이 월드 스페이스에서 동작하는 Unity 미니 모듈.

관성·스냅·경계 탄성과 **위로 끌어 뽑기(Pull)** 제스처를 지원합니다.  
[Merge Sticker Room](https://github.com/MinjunISAAC/StickerModule) · My Dream Room 에서 실제 사용된 코드를 독립 모듈로 분리했습니다.

---

## ✨ 핵심 기능

| 기능 | 설명 |
|------|------|
| **Canvas-free** | UGUI 없이 SpriteRenderer + SpriteMask 로 클리핑 |
| **관성 스크롤** | 플릭 속도를 반영한 momentum 파라미터 |
| **스냅** | 손을 떼면 가장 가까운 아이템 위치로 자동 정렬 |
| **경계 탄성** | 양 끝 경계 밖에서 고무줄 저항(Rubber Band) |
| **뽑기 제스처** | 위로 끌면 `IPullable` 아이템에 BeginPull() 위임 |
| **빈자리 애니** | 뽑힌 아이템이 올라갈수록 나머지 아이템이 부드럽게 메꿔짐 |
| **에디터 배열** | `ExecuteAlways` — Play 없이 씬 뷰에서 실시간 레이아웃 확인 |
| **Input 자동 분기** | Legacy Input Manager / New Input System 양쪽 지원 (`SPointer`) |

---

## 📁 파일 구조

```
Runtime/
├── UI_SpriteScrollView.cs   메인 스크롤 뷰 컴포넌트
├── IPullable.cs             뽑기 위임 인터페이스
├── SPointer.cs              Input 공용 포인터 헬퍼
└── Gunter.SpriteScrollView.asmdef
```

---

## 🚀 빠른 시작

### 1. 씬 세팅

```
ScrollView (GameObject)
├── BoxCollider2D          ← UI_SpriteScrollView 이 자동 요구
├── SpriteMask             ← 클리핑 영역 (viewportWidth × viewportHeight)
└── Content (Transform)   ← 아이템들의 부모
    ├── Item_0 (SpriteRenderer)
    ├── Item_1 (SpriteRenderer)
    └── ...
```

1. `ScrollView` 오브젝트에 **`UI_SpriteScrollView`** 컴포넌트 추가
2. `Content` Transform 을 Inspector 의 **Content** 필드에 연결
3. `SpriteMask` 의 크기를 `viewportWidth × viewportHeight` 에 맞게 조정
4. Play → 드래그로 스크롤 확인

### 2. 뽑기 제스처 사용

아이템에 `IPullable` 을 구현하면 위로 끄는 순간 `BeginPull()` 이 호출됩니다.

```csharp
using UnityEngine;
using Gunter.SpriteScrollView;

public class MySticker : MonoBehaviour, IPullable
{
    public void BeginPull(UI_SpriteScrollView scrollView, Camera cam, Vector2 pressWorld)
    {
        // 스크롤에서 분리
        scrollView.DetachItem(transform);

        // 이후 드래그 로직을 직접 구현
    }
}
```

---

## 🎚️ 주요 파라미터

### UI_SpriteScrollView

| 그룹 | 파라미터 | 설명 |
|------|---------|------|
| References | `content` | 아이템 부모 Transform |
| References | `targetCamera` | 스크린→월드 변환용 카메라 (비우면 Camera.main) |
| Viewport | `viewportWidth/Height` | 월드 단위 뷰포트 크기 |
| Layout | `spacing` | 아이템 간격 (stride, 월드 단위) |
| Layout | `paddingStart/End` | 양끝 여백 |
| Layout | `applyMaskInteraction` | 자식 SpriteRenderer 에 MaskInteraction 자동 적용 |
| Scroll | `snapToItem` | 손 놓을 때 가장 가까운 아이템으로 스냅 |
| Scroll | `settleSmoothTime` | 정착 감쇠 시간 (작을수록 빠름) |
| Scroll | `momentum` | 플릭 속도 반영량 |
| Scroll | `elasticLimit` | 경계 밖 최대 드래그 거리 (월드 단위) |
| Item Pull | `pullThreshold` | 위로 이만큼 끌면 뽑기 시작 (월드 단위) |
| Item Pull | `decideThreshold` | 스크롤/뽑기 방향 결정 최소 이동 거리 |
| Item Pull | `itemLayerMask` | 아이템 Collider2D 레이어 |
| Item Pull | `dragRoot` | 뽑힌 아이템이 재부모될 Transform (null=씬 루트) |

---

## 📐 Public API

```csharp
// 아이템 추가/제거 후 레이아웃 재계산
void Rebuild()

// 아이템을 스크롤에서 분리 (뽑기 시작 시 IPullable 내부에서 호출)
void DetachItem(Transform item)

// 배치 실패 시 원래 순서로 복귀
void ReturnItem(Transform item, int siblingIndex)

// 배치 성공 시 빈자리 완전히 메꿈
void EndLeaving()

// 특정 레이아웃 인덱스의 월드 위치 반환
Vector3 GetSlotWorldPosition(int layoutIndex)
```

---

## ⚙️ 요구 사항

- **Unity** 6000.0 이상
- **Input System** 1.0+ (Legacy Input 도 지원 — Player Settings 에서 자동 분기)
- **Physics 2D** — 아이템 감지에 `Physics2D.OverlapPointAll` 사용
- **카메라** — Perspective / Orthographic 모두 지원. Z 깊이 차이가 안 보이는 경우 Perspective 권장

---

## ⚠️ 주의 사항

- **SpriteMask 필수** — 클리핑 없이 쓰려면 `applyMaskInteraction = false` 로 끄면 됩니다.
- **Content 는 로컬 X 축 이동** — Content 의 부모가 회전/스케일되어 있으면 계산이 틀어질 수 있습니다.
- **Input System 패키지 설치** 시 Player Settings → Active Input Handling 설정을 확인하세요.

---

## 📄 라이선스

MIT
