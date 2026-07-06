using UnityEngine;

namespace Gunter.SpriteScrollView
{
    // UI_SpriteScrollView 와의 결합을 끊기 위한 뽑기(Pull) 인터페이스.
    // 스크롤뷰 아이템에 이 인터페이스를 구현하면 위로 끌어 뽑기 제스처를 위임받는다.
    public interface IPullable
    {
        void BeginPull(UI_SpriteScrollView scrollView, Camera cam, Vector2 pressWorld);
    }
}
