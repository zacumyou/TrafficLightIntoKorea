# 2.3.81

• 신호등과 점멸등을 선택하거나 배치·이동·삭제할 때 게임 효과음이 들립니다.
• 개별 편집 시 선택한 신호등의 직진·좌회전 경로와 관련 횡단보도만 표시합니다. 주의가 필요한 경로는 흐린 점선으로 구분합니다.
• 도시를 불러온 뒤 표지판 목록이 비어 있는 문제를 개선했습니다.
• 신호등이 많은 도시에서 교차로를 편집하거나 철거할 때 처리 부담을 줄였습니다.

• Added game sounds when selecting, placing, moving or removing traffic lights and flashing lights.
• The individual editor now highlights only the selected signal’s straight and left-turn paths and associated crossings. Faint dashed lines mark paths that require caution.
• Improved sign loading to prevent empty sign lists after opening a city.
• Reduced processing when editing or removing junctions in cities with many traffic lights.

# 2.3.77

• 개별 편집에서 SS 신호등과 헤드 단독형을 고를 수 있습니다. 설치한 신호등은 마우스로 옮길 수 있고 점멸등은 배치 구성을 복사할 수 있습니다.
• 새 교차로 자동 적용 시 모든 도로가 왕복 2차로 이하인 교차로는 기본적으로 건너뜁니다. 설정에서 포함할 수 있습니다.
• 개별 신호등 교체 시 높이 보정과 저장 후 에셋·위치 복원을 개선했습니다. 교체한 신호등이 많은 도시에서 복원 처리 부하를 줄였습니다.

• Choose super-short signals and attachable heads in the individual editor. Reposition installed signals with the mouse and copy an amber light’s setup.
• Automatic placement now skips new junctions where every road has at most two lanes. You can include them in settings.
• Improved height adjustment when switching heads and restoration of edited assets and positions after loading. Reduced processing during restoration in cities with many customized signals.

# 2.3.72

Cities: Skylines II 1.7 업데이트에 맞춰 호환성을 갱신했습니다.
Updated compatibility for Cities: Skylines II 1.7.

# 2.3.71

- 모드 설정과 신호등 편집 도구를 22개 언어로 사용할 수 있습니다. 기본값은 게임 언어입니다. 다른 언어를 쓰려면 모드 설정의 ‘일반 → 모드 언어’에서 선택하세요.
- 도로 → 유지보수에 점멸등 배치 도구를 추가했습니다. 해당 점멸등 에셋을 설치하면 세 가지 점멸 방식 중 하나를 골라 배치하고, 우클릭 드래그로 방향을 맞출 수 있습니다. 배치한 뒤에도 위치와 높이를 조절하거나 표지판과 부착물을 바꿀 수 있습니다.
- 신호등이 많은 도시에서 개별 신호등을 찾고 편집할 때 반복하던 작업을 줄였습니다.

- Use the mod settings and signal editing tools in 22 languages. The mod follows your game language by default. To choose another, open the mod settings and select General → Mod language.
- Place flashing warning lights from Roads → Maintenance. With the matching warning-light assets installed, choose from three flash patterns and drag with the right mouse button to aim the light. After placing it, you can adjust its position and height or change its signs and accessories.
- Reduced the work needed to find and edit individual signals in cities with many traffic lights.

# 2.3.70

고속도로 분기점에 신호등이 자동 생성되는 문제를 수정했습니다.

Fixed traffic lights being automatically added at highway junctions.

# 2.3.69

설정에서 새 교차로에 한국식 신호등을 자동 적용할 수 있습니다. 기본값은 꺼짐입니다.

You can now automatically add Korean traffic lights to newly built junctions. Turn this on in the mod settings.

# 2.3.66



2.3.40 업데이트 / Update

- 찾지 못한 교차로는 제한된 복원 검색 후 JSON의 별도 보관 목록으로 옮깁니다. 저장 이후 다음 로드에서 해당 항목을 반복 검색하지 않으며, 개별 신호등 설정은 보존합니다.
- 게임의 자식 객체 숨김 해제와 TLIK의 재숨김이 매 프레임 반복되던 경로를 수정했습니다. 한국식 신호등 신규 생성도 여러 프레임에 나눕니다.
- 반복적인 저장 키 계산, 렌더 상태 쓰기, 표지판 재검사와 맞은편 배치 계산을 줄였습니다.
- 60m 범위의 커서 수동 복제 배치와 복제 신호등 ±90도 회전을 추가했습니다. 수동 미리보기 객체의 생성·검색 등록 순서도 수정했습니다.
- SDK 빌드와 자동 회귀 검사를 통과했습니다. 실제 게임의 FPS 개선율이나 모든 로딩·렌더 멈춤 해소를 보장하지는 않습니다.

- Unmatched junction identifiers move to a dormant JSON list after bounded restore attempts. Once saved, they are excluded from automatic searches on the next load; individual signal settings are preserved.
- Fixed repeated native unhide/TLIK re-hide processing. New Korean signal instances are created over multiple frames.
- Reduced repeated save-key calculations, render-state writes, sign maintenance and opposite-side placement work.
- Added cursor-based duplicate placement within 60m and ±90-degree rotation for duplicate signals. Corrected preview creation/search-registration ordering.
- SDK builds and automated regression checks passed. In-game FPS gains and elimination of all loading/rendering stalls are not guaranteed.
