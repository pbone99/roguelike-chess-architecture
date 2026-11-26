using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum Team { White, Black }
public enum PieceType
{
    Pawn,
    Bishop,
    Knight,
    King,
    Rook,
    Queen,
    None,
}

/// <summary>
/// Represents an active board unit, bridging persistent <see cref="PieceSnapshot"/> stats
/// with grid combat resolution, progression, and in-world UI and audio feedback.
/// </summary>
public class Piece : MonoBehaviour
{
    // ui & models
    [SerializeField] private GameObject miniHpBar;
    [SerializeField] private GameObject hpBar;
    [SerializeField] private GameObject lvlDiamond;
    [SerializeField] private Image miniHealthBarFill;
    [SerializeField] private Image healthBarFill;
    [SerializeField] private Image xpBarFill;
    [SerializeField] private TextMeshProUGUI healthBarLabel;
    [SerializeField] private TextMeshProUGUI miniHealthBarLabel;
    [SerializeField] private TextMeshProUGUI xpBarLabel;
    public AudioSource source;
    public AudioClip hitSound;
    public AudioClip deathSound;
    [SerializeField] private GameObject popupTextPrefab;
    private Color originalColor;
    [SerializeField] private GameObject angelRing;
    private Renderer pieceRenderer;
    // position
    public Vector2Int startPos;
    public Vector2Int currentPos;
    // types
    public PieceType pieceType = PieceType.Pawn;
    public Team team = Team.White;
    // stats
    public PieceStats Stats;
    [HideInInspector] public float currentActionPoints = 0f;
    // id
    public string id;
    
    [HideInInspector] public RosterPiece rosterSlot; 
    [HideInInspector] public PieceSnapshot mySnapshot;
    
    public void SetupFromSnapshot(PieceSnapshot snapshot, RosterPiece rosterPiece)
    {
        mySnapshot = snapshot;
        rosterSlot = rosterPiece;
        id = snapshot.pieceId;
        pieceType = snapshot.pieceType;
        Stats = snapshot.stats;
        UpdateHealthBar();
        UpdateXPBar();
    }

    public void SetupAsEnemy(PieceSnapshot snapshot, Vector2Int position)
    {
        SetupFromSnapshot(snapshot, null);
        team = Team.Black;
        startPos = position;
        currentPos = position;
    }

    void Awake() 
    {
        pieceRenderer = GetComponentInChildren<Renderer>();
        originalColor = pieceRenderer.material.color;
    }

    public IEnumerator MakeMove(Vector2Int targetPos)
    {
        GridHighlightManager.Instance.ClearHighlights();
        Vector2Int lastPos = currentPos;
        yield return MoveAnimation(GridManager.GridPosToWorldPos(targetPos));
        
        Piece targetPiece = GridManager.GetPieceAt(targetPos);
        List<Piece> adjacentPieces = GridManager.GetAdjacentEnemies(targetPos, team);
        // Case 1: Piece exists at selected pos
        if (targetPiece != null)
        {
            targetPiece.TakeDamage(Stats.attack);
            // Piece moves back
            if (targetPiece.Stats.currentHp > 0)
            {
                yield return new WaitForSeconds(0.05f);
                yield return MoveAnimation(GridManager.GridPosToWorldPos(lastPos));
                StartCoroutine(HandleXPGain(Constants.ATTACK_XP_GAIN));
            }
            else
            {
                MoveToTarget(lastPos, targetPos, true);
            }
            GameManager.Instance.EndPlayerTurn();
        } // Case 2: No piece exists at selected pos or adjacent to it 
        else if (adjacentPieces.Count == 0 || !PieceStatsCalculator.CanAdjacentAttack(pieceType))
        {
            MoveToTarget(lastPos, targetPos);
            yield return null;
            GameManager.Instance.EndPlayerTurn();
        } // Case 3: A piece exists adjacent to target
        else
        {
            MoveToTarget(lastPos, targetPos);
            // Now we need to wait for another click
            GridHighlightManager.Instance.DisplayThreatHighlights(adjacentPieces, this);
        }
    }

    private IEnumerator MoveAnimation(Vector3 targetWorldPos)
    {
        float duration = 0.3f; // How fast the move is
        float elapsed = 0f;
        Vector3 startPosition = transform.position;
        float hopHeight = 0.75f; // Adjust this for a higher or lower jump

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float percent = elapsed / duration;

            // 1. Move horizontally toward the target
            Vector3 currentPos = Vector3.Lerp(startPosition, targetWorldPos, percent);

            // 2. Add a vertical "hop" using a Sine wave
            // Math: sin(0) is 0, sin(pi/2) is 1, sin(pi) is 0. 
            // This creates a perfect up-and-down arc.
            currentPos.y += Mathf.Sin(percent * Mathf.PI) * hopHeight;

            transform.position = currentPos;
            
            yield return null; // Wait for the next frame
        }

        // Ensure we snap exactly to the target at the end
        transform.position = targetWorldPos;
    }

    private IEnumerator AnimateDeath()
    {
        FileWriter.WriteAndLog($"{team} {pieceType} at {currentPos} died!");
        PlayDeathSound();
        BillBoard hb = GetComponentInChildren<BillBoard>();
        if (hb != null) hb.gameObject.SetActive(false);
        if (angelRing != null) angelRing.SetActive(true);
        float duration = 1.0f; // How long the animation lasts
        float elapsed = 0f;
    
        Vector3 startPos = transform.position;
        Vector3 endPos = startPos + Vector3.up * 3.0f; // Float up 3 units

        Renderer renderer = pieceRenderer;
        Material mat = renderer.material; // This creates a local instance so we don't mess up other pieces

        Renderer ringRenderer = angelRing.GetComponentInChildren<Renderer>();
        Material ringMat = ringRenderer.material;
        
        // 1. Setup Transparency (URP specific)
        ringMat.SetFloat("_Surface", 1); // 0 is Opaque, 1 is Transparent
        ringMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        ringMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        ringMat.SetInt("_ZWrite", 0);
        ringMat.DisableKeyword("_ALPHATEST_ON");
        ringMat.EnableKeyword("_ALPHABLEND_ON");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        mat.SetFloat("_Surface", 1); // 0 is Opaque, 1 is Transparent
        mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_ALPHABLEND_ON");

        // 2. The Animation Loop
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float normalizedTime = elapsed / duration;

            // Move Up
            transform.position = Vector3.Lerp(startPos, endPos, normalizedTime);

            // Fade Out Piece
            Color color = mat.color;
            color.a = Mathf.Lerp(1f, 0f, normalizedTime);
            mat.color = color;
            
            // Fade Out Ring
            Color ringColor = ringMat.color;
            ringColor.a = Mathf.Lerp(1f, 0f, normalizedTime);
            ringMat.color = ringColor;
            
            // Fade out death sound
            // --- FADE VOLUME ---
            if (source != null)
            {
                // Fades from 1.0 to 0.0 over the duration
                source.volume = Mathf.Lerp(1.0f, 0.0f, normalizedTime);
            }

            yield return null;
        }
        Destroy(gameObject);
        GameManager.Instance.RemovePieceFromQueue(this);
        GameManager.Instance.CheckRoundOver();
    }
    private IEnumerator FlashRed()
    {
        // Turn red
        pieceRenderer.material.color = Color.red;
    
        // Wait for a tiny bit (0.1 seconds)
        yield return new WaitForSeconds(0.1f);
    
        // Return to normal
        pieceRenderer.material.color = originalColor;
    }

    private void HandleTakeDamage()
    {
        PlayHitSound();
        if (Stats.currentHp <= 0)
        {
            StartCoroutine(AnimateDeath());
        }
        else
        {
            float percentage = (float) Stats.currentHp / Stats.maxHp;
            StartCoroutine(Animations.UpdateBarSlowly(percentage, healthBarFill, 0.5f, () => ShowBigUI(), () => ShowBigUI(false)));
            StartCoroutine(FlashRed());
            StartCoroutine(CameraShake.Instance.Shake(0.1f, 0.2f));
            UpdateHealthBar();
        }
    }

    private IEnumerator HandleXPGain(int xpGained)
    {
        Debug.Log($"{pieceType} gained {xpGained} XP");
        Stats.xp += xpGained;
        int maxXP = Constants.GetMaxXPForLevel(Stats.level);
        if (Stats.xp >= Constants.GetMaxXPForLevel(Stats.level))
        {
            yield return StartCoroutine(Animations.UpdateBarSlowly(1f, xpBarFill, 0.5f, () => ShowBigUI(), () => ShowBigUI(false))); 
        }
        else
        {
            float targetFill = (float)Stats.xp / maxXP;
            yield return StartCoroutine(Animations.UpdateBarSlowly(targetFill, xpBarFill, 0.5f, () => ShowBigUI(), () => ShowBigUI(false))); 
        }
        UpdateXPBar();
    }
    
    private void MoveToTarget(Vector2Int lastPos, Vector2Int targetPos, bool killedPieceAtTarget = false)
    {
        if (team == Team.White)
        {
            if (killedPieceAtTarget)
            {
                int xpGained = PieceStatsCalculator.GetPieceValue(GridManager.GetPieceAt(targetPos).pieceType) * Constants.KILL_XP_MULTIPLIER;
                StartCoroutine(HandleXPGain(xpGained));

            }
        }
        currentPos = targetPos;
        GridManager.MovePiece(lastPos, targetPos);
    }
    
    private void PlayHitSound()
    {
        if (source != null && hitSound != null)
        {
            source.PlayOneShot(hitSound);
        }
    }
    
    private void PlayDeathSound()
    {
        if (source != null && deathSound != null)
        {
            source.PlayOneShot(deathSound);
        }
    }
    
    private void TakeDamage(int damage)
    {
        Stats.currentHp -= damage;
        HandleTakeDamage();
    }
    
    public void UpdateHealthBar()
    {
        // Simple math: Current / Max gives a 0 to 1 value
        float percentage = (float)Stats.currentHp / Stats.maxHp;
        miniHealthBarFill.fillAmount = percentage;
        healthBarFill.fillAmount = percentage;
        healthBarLabel.text = $"{pieceType.ToString()} HP({Stats.currentHp}/{Stats.maxHp})";
        miniHealthBarLabel.text = $"HP:{Stats.currentHp}/{Stats.maxHp}";
    }

    public void UpdateXPBar()
    {
        float percentage = (float)Stats.xp / Constants.GetMaxXPForLevel(Stats.level);
        xpBarFill.fillAmount = percentage;
        xpBarLabel.text = Stats.level.ToString();
    }
    

    public void ShowPopup(string message, Color color)
    {
        // Spawn at current position + 2 units up
        Vector3 spawnPos = transform.position + Vector3.up * 2f;
        GameObject popup = Instantiate(popupTextPrefab, spawnPos, Quaternion.identity);
    
        // Pass the data to the popup script
        popup.GetComponent<FloatingText>().Setup(message, color);
    }

    public void ShowBigUI(bool show = true)
    {
        if (this.Stats.currentHp <= 0)
        {
            return;
        }
        SetFocus(show);
        miniHpBar.SetActive(!show);
        hpBar.SetActive(show);
        if (lvlDiamond != null)
        {
            lvlDiamond.SetActive(show);
        }
    }
    
    private void SetFocus(bool isFocused)
    {
        Canvas canvas = GetComponentInChildren<Canvas>();
    
        // Check 'Override Sorting' to make the Order actually work
        canvas.overrideSorting = true;

        // Focused = 100 (Front), Unfocused = 0 (Back)
        canvas.sortingOrder = isFocused ? 100 : 0;
    }

    public int GetInitiative()
    {
        return Stats.initiative;
    }
}
