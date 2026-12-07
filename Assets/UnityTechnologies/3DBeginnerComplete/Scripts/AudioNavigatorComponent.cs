using FMODUnity;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class AudioNavigatorComponent : MonoBehaviour
{
    public Transform player;
    public GameManager gameManager;

    // sonido directo
    private StudioEventEmitter audioSource;
    private float occlusionFactor;
    public float grosorMaximo = 1f;
    public float distanciaMax = 20f;

    // sonido indirecto
    public StudioEventEmitter audioIndirecto;
    [Range(0f, 1f)] public float volumenIndirecto = 0.6f;
    private float volumenIndirectoActual;

    private NavMeshPath camino;
    void Start()
    {
        GameObject gameManagerObject = GameObject.FindWithTag("GameManager");
        if (gameManagerObject != null)
        {
            gameManager = gameManagerObject.GetComponent<GameManager>();
            if (gameManager == null)
            {
                Debug.LogWarning("No se encontró un componente 'GameManager' en el objeto 'GameManager' correspondiente.");
            }
        }
        else
        {
            Debug.LogWarning("No se encontró un objeto con la etiqueta 'GameManager'.");
        }

        GameObject playerObject = GameObject.FindWithTag("Player");
        if (playerObject != null)
        {
            player = playerObject.transform;
        }
        else
        {
            Debug.LogWarning("No se encontró un objeto con la etiqueta 'Player'.");
        }
        audioSource = GetComponent<StudioEventEmitter>();

        camino = new NavMeshPath();
    }

    private float MedirGrosor()
    {
        Vector3 origen = transform.position;
        Vector3 destino = player.position;
        Vector3 direccion = (destino - origen).normalized;
        float distancia = Vector3.Distance(origen, destino);
        float grosorTotal = 0f;

        RaycastHit[] paredes = Physics.RaycastAll(
            origen, direccion, distancia,
            LayerMask.GetMask("PARED"),
            QueryTriggerInteraction.Ignore
        );

        foreach (RaycastHit entrada in paredes)
        {
            Ray rayoInverso = new Ray(destino, -direccion);

            if (entrada.collider.Raycast(
                rayoInverso, out RaycastHit salida, distancia))
            {
                grosorTotal += Mathf.Max(
                    0f, distancia - entrada.distance - salida.distance);
            }
        }

        return grosorTotal;
    }

    private float MedirDistancia()
    {
        camino.ClearCorners(); // evita conservar las esquinas de un camino anterior

        bool encontrado = NavMesh.CalculatePath(
            transform.position, player.position,
            NavMesh.AllAreas, camino
        );

        if (!encontrado || camino.status != NavMeshPathStatus.PathComplete)
            return distanciaMax;

        float distancia = 0f;
        Vector3[] puntos = camino.corners;

        for (int i = 1; i < puntos.Length; i++)
        {
            distancia += Vector3.Distance(puntos[i - 1], puntos[i]);
        }

        return distancia;
    }

    private void ActualizarIndirecto(bool hayPared, float distanciaCamino)
    {
        if (audioIndirecto == null) return;

        Vector3[] puntos = camino.corners;

        bool rutaValida = hayPared && audioSource.IsPlaying()
            && camino.status == NavMeshPathStatus.PathComplete
            && puntos.Length > 2;

        // ultima esquina debe tener salida libre hacia el jugador.
        if (rutaValida)
            rutaValida = !Physics.Linecast(
                puntos[puntos.Length - 2] + Vector3.up * 0.5f,
                player.position + Vector3.up * 0.5f,
                LayerMask.GetMask("PARED"),
                QueryTriggerInteraction.Ignore);

        float objetivo = rutaValida
            ? volumenIndirecto * Mathf.Clamp01(
                1f - distanciaCamino / Mathf.Max(0.01f, distanciaMax))
            : 0f;

        if (objetivo > 0f)
        {
            audioIndirecto.transform.position =
                puntos[puntos.Length - 2] + Vector3.up * 0.5f;

            if (!audioIndirecto.IsActive)
            {
                audioIndirecto.Play();

                // Arranca en el mismo momento del bucle que el directo.
                if (audioSource.EventInstance.isValid()
                    && audioIndirecto.EventInstance.isValid())
                {
                    audioSource.EventInstance.getTimelinePosition(out int tiempo);
                    audioIndirecto.EventInstance.setTimelinePosition(tiempo);
                }
            }

            if (audioSource.EventInstance.getParameterByName(
                "Velocidad", out float velocidad) == FMOD.RESULT.OK)
                audioIndirecto.SetParameter("Velocidad", velocidad);

            audioIndirecto.SetParameter("Oclusion", 0f);
        }

        volumenIndirectoActual = Mathf.MoveTowards(
            volumenIndirectoActual, objetivo, 3f * Time.deltaTime);

        if (audioIndirecto.EventInstance.isValid())
            audioIndirecto.EventInstance.setVolume(volumenIndirectoActual);

        if (objetivo == 0f && volumenIndirectoActual <= 0.001f
            && audioIndirecto.IsActive)
            audioIndirecto.Stop();
    }

    private void OnDisable()
    {
        if (audioIndirecto != null)
            audioIndirecto.Stop();

        volumenIndirectoActual = 0f;
    }

    // Update is called once per frame
    void Update()
    {
        if (player == null || audioSource == null)
            return;

        bool hayPared = Physics.Linecast(
                        transform.position,
                        player.position,
                        LayerMask.GetMask("PARED"),
                        QueryTriggerInteraction.Ignore
);
        float distanciaCamino = 0f;
        if (hayPared){
            float grosor = MedirGrosor();
            distanciaCamino = MedirDistancia();

            float grosorFactor = Mathf.Clamp01(grosor / grosorMaximo);
            float distanciaFactor = Mathf.Clamp01(distanciaCamino / distanciaMax);

            occlusionFactor = grosorFactor * 0.4f + distanciaFactor * 0.6f;
        }
        else
        {
            occlusionFactor = 0;
        }
        audioSource.SetParameter("Oclusion", occlusionFactor);
        ActualizarIndirecto(hayPared, distanciaCamino);
    }
}
